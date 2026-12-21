using Data.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Service.Workflow;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Service.Messaging
{
    public interface IInboxWorkflowService
    {
        Task<int> GetUnreadCountAsync(int userId, string roleCode, CancellationToken ct = default);
        Task<WorkflowTransitionResult> ExecuteTransitionAsync(
            int applicationId,
            string actionCode,
            int actorUserId,
            string actorRoleCode,
            string? remarks,
            bool hasConflictOfInterest = false,
            string? conflictDetails = null,
            decimal? approvedAmountZar = null,
            string? paymentReference = null,
            CancellationToken ct = default);

        Task<InboxPageViewModel> GetInboxWithFullDossierAsync(
            int userId,
            string roleCode,
            int? applicationId,
            string? filter,
            string? query,
            CancellationToken ct = default);

        Task<int> SendDirectMessageAsync(
            int applicationId,
            int authorUserId,
            string body,
            bool isConfidential,
            CancellationToken ct = default);
    }

    public sealed class WorkflowTransitionResult
    {
        public bool Succeeded { get; set; }
        public string Message { get; set; } = string.Empty;
        public string NewStatusCode { get; set; } = string.Empty;
        public string? CaseNumber { get; set; }
    }

    public class InboxWorkflowService : IInboxWorkflowService
    {
        private readonly ApcDbContext _db;

        public InboxWorkflowService(ApcDbContext db)
        {
            _db = db;
        }

        private static bool IsOversightOrStaff(string roleCode) =>
            roleCode is ApcRoleCodes.AarAdmin
                or ApcRoleCodes.ResearchManager
                or ApcRoleCodes.FinanceOfficer
                or ApcRoleCodes.Hod
                or ApcRoleCodes.Auditor
                or ApcRoleCodes.SystemAdmin;

        private static bool CanSeeConfidential(string roleCode) =>
            roleCode is ApcRoleCodes.AarAdmin
                or ApcRoleCodes.ResearchManager
                or ApcRoleCodes.FinanceOfficer
                or ApcRoleCodes.Hod
                or ApcRoleCodes.Auditor;

        public async Task<int> GetUnreadCountAsync(int userId, string roleCode, CancellationToken ct = default)
        {
            if (userId <= 0) return 0;

            bool isStaff = IsOversightOrStaff(roleCode);
            bool allowConf = CanSeeConfidential(roleCode);

            return await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT COUNT(1) AS [Value]
                      FROM [apc].[CaseMessage] m
                      INNER JOIN [apc].[Application] a ON a.[ApplicationId] = m.[ApplicationId]
                      LEFT JOIN [apc].[CaseMessageRead] r
                             ON r.[CaseMessageId] = m.[CaseMessageId]
                            AND r.[UserId] = {0}
                      WHERE m.[AuthorUserId] <> {0}
                        AND r.[CaseMessageReadId] IS NULL
                        AND ({1} = 1 OR m.[IsConfidential] = 0)
                        AND ({2} = 1 OR a.[ApplicantUserId] = {0})",
                    userId,
                    allowConf ? 1 : 0,
                    isStaff ? 1 : 0)
                .FirstOrDefaultAsync(ct);
        }

        public async Task<WorkflowTransitionResult> ExecuteTransitionAsync(
            int applicationId,
            string actionCode,
            int actorUserId,
            string actorRoleCode,
            string? remarks,
            bool hasConflictOfInterest = false,
            string? conflictDetails = null,
            decimal? approvedAmountZar = null,
            string? paymentReference = null,
            CancellationToken ct = default)
        {
            var header = await _db.Database
                .SqlQueryRaw<AppHeaderRow>(
                    @"SELECT a.[ApplicationId],
                             a.[ApplicantUserId],
                             COALESCE(a.[CaseNumber], '') AS [CaseNumber],
                             COALESCE(st.[Code], 'Draft') AS [StatusCode]
                      FROM [apc].[Application] a
                      LEFT JOIN [apc].[ApplicationStatus] st ON st.[StatusId] = a.[StatusId]
                      WHERE a.[ApplicationId] = {0}",
                    applicationId)
                .FirstOrDefaultAsync(ct);

            if (header is null)
                return new WorkflowTransitionResult { Succeeded = false, Message = $"Application #{applicationId} was not found." };

            if (actorRoleCode != ApcRoleCodes.Applicant && header.ApplicantUserId == actorUserId)
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = "Segregation of Duties violation: You cannot screen, review, endorse, or approve your own application."
                };
            }

            if (hasConflictOfInterest && actionCode is ApcActionCodes.Approve or ApcActionCodes.PartiallyApprove or ApcActionCodes.SubmitReviewRecommendation)
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = "Conflict of Interest declared: You cannot score or approve an application where you have a conflict of interest."
                };
            }

            bool isOwner = header.ApplicantUserId == actorUserId;
            var rule = ApcWorkflowEngine
                .GetAvailableTransitions(header.StatusCode, actorRoleCode, isOwner)
                .FirstOrDefault(r => string.Equals(r.ActionCode, actionCode, StringComparison.OrdinalIgnoreCase));

            if (rule is null)
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = $"Action '{actionCode}' is not permitted for role '{actorRoleCode}' while application is in '{header.StatusCode}'."
                };
            }

            if (rule.RequiresRemarks && string.IsNullOrWhiteSpace(remarks))
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = $"Remarks/reason are required when performing '{rule.ActionLabel}'."
                };
            }

            if (actionCode == ApcActionCodes.PartiallyApprove && (!approvedAmountZar.HasValue || approvedAmountZar.Value <= 0))
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = "Approved ZAR amount must be greater than zero for partial approval."
                };
            }

            if (actionCode == ApcActionCodes.RecordPaid && string.IsNullOrWhiteSpace(paymentReference))
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = "EFT / remittance payment reference is required before marking an application as Paid."
                };
            }

            if (actionCode is ApcActionCodes.Submit or ApcActionCodes.Resubmit)
            {
                var validationError = await ValidatePreSubmissionAsync(applicationId, ct);
                if (validationError is not null)
                {
                    return new WorkflowTransitionResult { Succeeded = false, Message = validationError };
                }
            }

            int targetStatusId = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) [StatusId] AS [Value]
                      FROM [apc].[ApplicationStatus]
                      WHERE UPPER(LTRIM(RTRIM([Code]))) = UPPER({0})",
                    rule.TargetStatus)
                .FirstOrDefaultAsync(ct);

            if (targetStatusId <= 0)
            {
                return new WorkflowTransitionResult
                {
                    Succeeded = false,
                    Message = $"Target status '{rule.TargetStatus}' is not configured in [apc].[ApplicationStatus]."
                };
            }

            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            string caseNumber = header.CaseNumber;
            if (rule.TargetStatus is ApcStatusCodes.Submitted or ApcStatusCodes.Resubmitted && string.IsNullOrWhiteSpace(caseNumber))
            {
                var pAppId = new SqlParameter("@ApplicationId", applicationId);
                var pYear = new SqlParameter("@CalendarYear", DateTime.UtcNow.Year);
                var pOut = new SqlParameter("@CaseNumber", SqlDbType.NVarChar, 40)
                {
                    Direction = ParameterDirection.Output
                };

                await _db.Database.ExecuteSqlRawAsync(
                    "EXEC [apc].[usp_AllocateCaseNumber] @ApplicationId, @CalendarYear, @CaseNumber OUTPUT",
                    [pAppId, pYear, pOut],
                    ct);

                caseNumber = pOut.Value?.ToString() ?? string.Empty;
            }

            DateTime nowUtc = DateTime.UtcNow;

            await _db.Database.ExecuteSqlRawAsync(
                @"UPDATE [apc].[Application]
                  SET [StatusId] = {0},
                      [CaseNumber] = COALESCE(NULLIF({1}, ''), [CaseNumber]),
                      [IsLocked] = {2},
                      [SubmittedAt] = CASE WHEN {3} = 1 AND [SubmittedAt] IS NULL THEN {4} ELSE [SubmittedAt] END,
                      [ClosedAt] = CASE WHEN {5} = 1 THEN {4} ELSE [ClosedAt] END,
                      [ModifiedByUserId] = {6},
                      [LastSavedAt] = {4}
                  WHERE [ApplicationId] = {7}",
                [
                    targetStatusId,
                    caseNumber,
                    rule.LockRecord ? 1 : 0,
                    rule.TargetStatus == ApcStatusCodes.Submitted ? 1 : 0,
                    nowUtc,
                    rule.TargetStatus == ApcStatusCodes.Closed ? 1 : 0,
                    actorUserId,
                    applicationId
                ],
                ct);

            if (actionCode == ApcActionCodes.RecordPaid)
            {
                var feeRow = await _db.ApplicationFees
                    .AsNoTracking()
                    .Where(f => f.ApplicationId == applicationId && f.IsCurrent)
                    .FirstOrDefaultAsync(ct);

                decimal paidAmount = approvedAmountZar ?? feeRow?.AmountRequested ?? 0m;
                string currencyCode = string.IsNullOrWhiteSpace(feeRow?.CurrencyCode) ? "ZAR" : feeRow!.CurrencyCode;

                await _db.Database.ExecuteSqlRawAsync(
                    @"INSERT INTO [apc].[Payment]
                      ([ApplicationId], [Status], [Amount], [CurrencyCode], [PaidAt], [TransactionReference], [RecordedByUserId], [RecordedAt])
                      VALUES ({0}, N'Paid', {1}, {2}, {3}, {4}, {5}, {3})",
                    [applicationId, paidAmount, currencyCode, nowUtc, paymentReference!.Trim(), actorUserId],
                    ct);
            }

            await _db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO [apc].[ApplicationStatusHistory]
                  ([ApplicationId], [FromStatusCode], [ToStatusCode], [ActionCode], [ActorUserId], [ActorRoleCode], [Remarks], [CreatedAt])
                  VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7})",
                [
                    applicationId,
                    header.StatusCode,
                    rule.TargetStatus,
                    rule.ActionCode,
                    actorUserId,
                    actorRoleCode,
                    remarks?.Trim() ?? string.Empty,
                    nowUtc
                ],
                ct);

            await _db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO [apc].[AuditEvent]
                  ([OccurredAt], [UserId], [EventType], [EntityName], [EntityId], [ApplicationId], [Summary])
                  VALUES ({0}, {1}, {2}, N'Application', {3}, {4}, {5})",
                [
                    nowUtc,
                    actorUserId,
                    $"Workflow.{rule.ActionCode}",
                    applicationId.ToString(),
                    applicationId,
                    $"{header.StatusCode} -> {rule.TargetStatus} (Case: {caseNumber})"
                ],
                ct);

            var extraDetails = new List<string>();
            if (!string.IsNullOrWhiteSpace(caseNumber)) extraDetails.Add($"Case #: {caseNumber}");
            if (approvedAmountZar.HasValue) extraDetails.Add($"Approved ZAR: R {approvedAmountZar.Value:N2}");
            if (!string.IsNullOrWhiteSpace(paymentReference)) extraDetails.Add($"Payment Ref: {paymentReference.Trim()}");
            if (!string.IsNullOrWhiteSpace(conflictDetails)) extraDetails.Add($"COI Note: {conflictDetails.Trim()}");

            var msgBody = $"[{rule.ActionLabel} -> {rule.TargetStatus}]\n{rule.DefaultNotificationMessage}"
                + (extraDetails.Count > 0 ? $"\n{string.Join(" | ", extraDetails)}" : string.Empty)
                + (!string.IsNullOrWhiteSpace(remarks) ? $"\n\nRemarks: {remarks.Trim()}" : string.Empty);

            await SendDirectMessageAsync(applicationId, actorUserId, msgBody, rule.IsConfidentialNote, ct);

            await tx.CommitAsync(ct);

            return new WorkflowTransitionResult
            {
                Succeeded = true,
                Message = $"{rule.ActionLabel} completed. Status is now '{rule.TargetStatus}'.",
                NewStatusCode = rule.TargetStatus,
                CaseNumber = caseNumber
            };
        }

        private async Task<string?> ValidatePreSubmissionAsync(int applicationId, CancellationToken ct)
        {
            var applicantCount = await _db.ApplicationApplicants.CountAsync(x => x.ApplicationId == applicationId && x.IsCurrent, ct);
            if (applicantCount == 0)
                return "Pre-submission check failed: Section A (Applicant Profile) must be saved before submitting.";

            var article = await _db.ApplicationArticles
                .Where(x => x.ApplicationId == applicationId && x.IsCurrent)
                .FirstOrDefaultAsync(ct);

            if (article is null || string.IsNullOrWhiteSpace(article.ManuscriptTitle))
                return "Pre-submission check failed: Section B (Manuscript Title & Publication Details) is required.";

            var authors = await _db.Authors
                .Where(x => x.ApplicationId == applicationId && x.IsCurrent)
                .ToListAsync(ct);

            if (authors.Count == 0)
                return "Pre-submission check failed: At least one author is required.";

            if (!authors.Any(a => a.IsCorresponding))
                return "Pre-submission check failed: At least one corresponding author must be designated.";

            var journal = await _db.ApplicationJournals
                .Where(x => x.ApplicationId == applicationId && x.IsCurrent)
                .FirstOrDefaultAsync(ct);

            if (journal is null || string.IsNullOrWhiteSpace(journal.JournalName))
                return "Pre-submission check failed: Section C (Journal & Open Access Details) is required.";

            var fee = await _db.ApplicationFees
                .Where(x => x.ApplicationId == applicationId && x.IsCurrent)
                .FirstOrDefaultAsync(ct);

            if (fee is null || fee.AmountRequested <= 0)
                return "Pre-submission check failed: Section D (APC Fee & Requested Amount) must be greater than zero.";

            var declarationValid = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) 1 AS [Value]
                      FROM [apc].[Declaration]
                      WHERE [ApplicationId] = {0}
                        AND [IsCurrent] = 1
                        AND [AccuracyDeclared] = 1
                        AND [OtherFundingDeclared] = 1
                        AND [NoDuplicateDeclared] = 1
                        AND [PublicationEthicsDeclared] = 1
                        AND [PopiaAcknowledged] = 1
                        AND LEN(LTRIM(RTRIM(COALESCE([SignatureName], '')))) > 0",
                    applicationId)
                .FirstOrDefaultAsync(ct);

            if (declarationValid == 0)
                return "Pre-submission check failed: Section E declarations and electronic signature must be completed before submitting.";

            var docTypesPresent = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT [DocumentTypeId] AS [Value]
                      FROM [apc].[Attachment]
                      WHERE [ApplicationId] = {0}
                        AND [DocumentTypeId] IN (2, 3)",
                    applicationId)
                .Distinct()
                .ToListAsync(ct);

            if (!docTypesPresent.Contains(2) || !docTypesPresent.Contains(3))
                return "Pre-submission check failed: Publisher invoice/quotation (Doc #2) and manuscript/accepted version (Doc #3) are required.";

            if (!string.IsNullOrWhiteSpace(article.ManuscriptTitleKey))
            {
                var dupId = await _db.Database
                    .SqlQueryRaw<int>(
                        @"SELECT TOP (1) ar.[ApplicationId] AS [Value]
                          FROM [apc].[ApplicationArticle] ar
                          INNER JOIN [apc].[Application] a ON a.[ApplicationId] = ar.[ApplicationId]
                          INNER JOIN [apc].[ApplicationStatus] st ON st.[StatusId] = a.[StatusId]
                          WHERE ar.[ApplicationId] <> {0}
                            AND ar.[IsCurrent] = 1
                            AND ar.[ManuscriptTitleKey] = {1}
                            AND st.[Code] NOT IN ('Draft', 'Declined', 'Withdrawn')",
                        applicationId,
                        article.ManuscriptTitleKey)
                    .FirstOrDefaultAsync(ct);

                if (dupId > 0)
                {
                    return $"Pre-submission check failed: A duplicate active application (#{dupId}) with the same manuscript title already exists.";
                }
            }

            return null;
        }

        public async Task<int> SendDirectMessageAsync(
            int applicationId,
            int authorUserId,
            string body,
            bool isConfidential,
            CancellationToken ct = default)
        {
            return await _db.Database
                .SqlQueryRaw<int>(
                    @"INSERT INTO [apc].[CaseMessage] ([ApplicationId], [AuthorUserId], [Body], [IsConfidential], [CreatedAt])
                      OUTPUT INSERTED.[CaseMessageId] AS [Value]
                      VALUES ({0}, {1}, {2}, {3}, SYSUTCDATETIME())",
                    applicationId,
                    authorUserId,
                    body.Trim(),
                    isConfidential)
                .FirstAsync(ct);
        }

        public async Task<InboxPageViewModel> GetInboxWithFullDossierAsync(
            int userId,
            string roleCode,
            int? applicationId,
            string? filter,
            string? query,
            CancellationToken ct = default)
        {
            bool isStaff = IsOversightOrStaff(roleCode);
            bool allowConf = CanSeeConfidential(roleCode);

            var vm = new InboxPageViewModel
            {
                CurrentUserId = userId,
                CurrentRoleCode = roleCode,
                Filter = string.IsNullOrWhiteSpace(filter) ? "all" : filter.Trim().ToLowerInvariant(),
                SearchQuery = query?.Trim()
            };

            var rawMessages = await _db.Database
                .SqlQueryRaw<RawInboxRow>(
                    @"SELECT
                        m.[CaseMessageId],
                        m.[ApplicationId],
                        COALESCE(a.[CaseNumber], CONCAT('APP-', a.[ApplicationId])) AS [CaseNumber],
                        m.[AuthorUserId],
                        COALESCE(NULLIF(LTRIM(RTRIM(u.[FullName])), ''), NULLIF(LTRIM(RTRIM(u.[Email])), ''), CONCAT('User #', m.[AuthorUserId])) AS [AuthorName],
                        m.[Body],
                        m.[IsConfidential],
                        m.[CreatedAt],
                        CAST(CASE WHEN m.[AuthorUserId] = {0} OR r.[CaseMessageReadId] IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS [IsRead],
                        COALESCE(art.[ManuscriptTitle], CONCAT('Application #', a.[ApplicationId])) AS [ManuscriptTitle],
                        COALESCE(st.[Code], 'Draft') AS [StatusCode],
                        COALESCE(st.[Name], 'Draft') AS [StatusName],
                        COALESCE(appu.[FullName], 'Applicant') AS [ApplicantName],
                        COALESCE(appu.[EmployeeNumber], '') AS [ApplicantEmployeeNumber]
                      FROM [apc].[CaseMessage] m
                      INNER JOIN [apc].[Application] a ON a.[ApplicationId] = m.[ApplicationId]
                      LEFT JOIN [apc].[AppUser] u ON u.[UserId] = m.[AuthorUserId]
                      LEFT JOIN [apc].[ApplicationStatus] st ON st.[StatusId] = a.[StatusId]
                      LEFT JOIN [apc].[CaseMessageRead] r
                             ON r.[CaseMessageId] = m.[CaseMessageId]
                            AND r.[UserId] = {0}
                      OUTER APPLY (
                          SELECT TOP (1) ar.[ManuscriptTitle]
                          FROM [apc].[ApplicationArticle] ar
                          WHERE ar.[ApplicationId] = a.[ApplicationId]
                          ORDER BY ar.[IsCurrent] DESC, ar.[VersionNo] DESC
                      ) art
                      OUTER APPLY (
                          SELECT TOP (1) aa.[FullName], aa.[EmployeeNumber]
                          FROM [apc].[ApplicationApplicant] aa
                          WHERE aa.[ApplicationId] = a.[ApplicationId]
                          ORDER BY aa.[IsCurrent] DESC, aa.[VersionNo] DESC
                      ) appu
                      WHERE ({1} = 1 OR m.[IsConfidential] = 0)
                        AND ({2} = 1 OR a.[ApplicantUserId] = {0})
                      ORDER BY m.[CreatedAt] DESC",
                    userId,
                    allowConf ? 1 : 0,
                    isStaff ? 1 : 0)
                .ToListAsync(ct);

            var grouped = rawMessages
                .GroupBy(x => x.ApplicationId)
                .Select(g =>
                {
                    var latest = g.OrderByDescending(x => x.CreatedAt).First();
                    return new InboxThreadSummaryViewModel
                    {
                        ApplicationId = g.Key,
                        CaseNumber = latest.CaseNumber,
                        ApplicantName = latest.ApplicantName,
                        ApplicantEmployeeNumber = latest.ApplicantEmployeeNumber,
                        ManuscriptTitle = latest.ManuscriptTitle,
                        StatusCode = latest.StatusCode,
                        ApplicationStatus = latest.StatusName,
                        LastSenderName = latest.AuthorName,
                        LastMessagePreview = latest.Body.Length > 100 ? latest.Body[..100] + "..." : latest.Body,
                        LastMessageAt = latest.CreatedAt,
                        UnreadCount = g.Count(x => !x.IsRead && x.AuthorUserId != userId),
                        TotalMessages = g.Count()
                    };
                })
                .OrderByDescending(t => t.LastMessageAt)
                .ToList();

            if (!string.IsNullOrWhiteSpace(vm.SearchQuery))
            {
                grouped = grouped.Where(t =>
                    t.ApplicationId.ToString().Contains(vm.SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                    t.CaseNumber.Contains(vm.SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                    t.ApplicantName.Contains(vm.SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                    t.ApplicantEmployeeNumber.Contains(vm.SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                    t.ManuscriptTitle.Contains(vm.SearchQuery, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (vm.Filter == "unread")
            {
                grouped = grouped.Where(t => t.UnreadCount > 0).ToList();
            }

            vm.Threads = grouped;
            int? activeAppId = applicationId ?? grouped.FirstOrDefault()?.ApplicationId;
            vm.SelectedApplicationId = activeAppId;

            if (activeAppId is > 0)
            {
                await _db.Database.ExecuteSqlRawAsync(
                    @"INSERT INTO [apc].[CaseMessageRead] ([CaseMessageId], [UserId], [ReadAt])
                      SELECT m.[CaseMessageId], {1}, SYSUTCDATETIME()
                      FROM [apc].[CaseMessage] m
                      LEFT JOIN [apc].[CaseMessageRead] r
                             ON r.[CaseMessageId] = m.[CaseMessageId]
                            AND r.[UserId] = {1}
                      WHERE m.[ApplicationId] = {0}
                        AND m.[AuthorUserId] <> {1}
                        AND r.[CaseMessageReadId] IS NULL",
                    [activeAppId.Value, userId],
                    ct);

                vm.ActiveMessages = rawMessages
                    .Where(m => m.ApplicationId == activeAppId.Value)
                    .OrderBy(m => m.CreatedAt)
                    .Select(m => new InboxMessageItemViewModel
                    {
                        CaseMessageId = m.CaseMessageId,
                        ApplicationId = m.ApplicationId,
                        AuthorUserId = m.AuthorUserId,
                        AuthorName = m.AuthorName,
                        Body = m.Body,
                        IsConfidential = m.IsConfidential,
                        IsMine = m.AuthorUserId == userId,
                        CreatedAt = m.CreatedAt
                    })
                    .ToList();

                var activeSummary = vm.Threads.FirstOrDefault(t => t.ApplicationId == activeAppId.Value);
                if (activeSummary is not null) activeSummary.UnreadCount = 0;

                vm.SelectedDossier = await BuildFullDossierAsync(activeAppId.Value, userId, roleCode, ct);
            }

            vm.UnreadCount = await GetUnreadCountAsync(userId, roleCode, ct);
            return vm;
        }

        private async Task<FullApplicantDossierViewModel?> BuildFullDossierAsync(
            int applicationId,
            int viewerUserId,
            string viewerRoleCode,
            CancellationToken ct)
        {
            var header = await _db.Database
                .SqlQueryRaw<AppHeaderRow>(
                    @"SELECT a.[ApplicationId],
                             a.[ApplicantUserId],
                             COALESCE(a.[CaseNumber], CONCAT('APP-', a.[ApplicationId])) AS [CaseNumber],
                             COALESCE(st.[Code], 'Draft') AS [StatusCode]
                      FROM [apc].[Application] a
                      LEFT JOIN [apc].[ApplicationStatus] st ON st.[StatusId] = a.[StatusId]
                      WHERE a.[ApplicationId] = {0}",
                    applicationId)
                .FirstOrDefaultAsync(ct);

            if (header is null) return null;

            var applicant = await _db.ApplicationApplicants
                .AsNoTracking()
                .Where(x => x.ApplicationId == applicationId)
                .OrderByDescending(x => x.IsCurrent)
                .ThenByDescending(x => x.VersionNo)
                .FirstOrDefaultAsync(ct);

            var article = await _db.ApplicationArticles
                .AsNoTracking()
                .Where(x => x.ApplicationId == applicationId)
                .OrderByDescending(x => x.IsCurrent)
                .ThenByDescending(x => x.VersionNo)
                .FirstOrDefaultAsync(ct);

            var authors = await _db.Authors
                .AsNoTracking()
                .Where(x => x.ApplicationId == applicationId && x.IsCurrent)
                .OrderBy(x => x.SequenceNo)
                .ToListAsync(ct);

            var journal = await _db.ApplicationJournals
                .AsNoTracking()
                .Where(x => x.ApplicationId == applicationId)
                .OrderByDescending(x => x.IsCurrent)
                .ThenByDescending(x => x.VersionNo)
                .FirstOrDefaultAsync(ct);

            var fee = await _db.ApplicationFees
                .AsNoTracking()
                .Where(x => x.ApplicationId == applicationId)
                .OrderByDescending(x => x.IsCurrent)
                .ThenByDescending(x => x.VersionNo)
                .FirstOrDefaultAsync(ct);

            var attachments = await _db.Database
                .SqlQueryRaw<DossierAttachmentRow>(
                    @"SELECT att.[DocumentTypeId],
                             ver.[AttachmentVersionId] AS [VersionId],
                             ver.[FileName],
                             ver.[UploadedAt]
                      FROM [apc].[Attachment] att
                      CROSS APPLY (
                          SELECT TOP (1) v.[AttachmentVersionId], v.[FileName], v.[UploadedAt]
                          FROM [apc].[AttachmentVersion] v
                          WHERE v.[AttachmentId] = att.[AttachmentId]
                          ORDER BY v.[VersionNo] DESC, v.[AttachmentVersionId] DESC
                      ) ver
                      WHERE att.[ApplicationId] = {0}
                      ORDER BY att.[DocumentTypeId] ASC",
                    applicationId)
                .ToListAsync(ct);

            var history = await _db.Database
                .SqlQueryRaw<DossierHistoryRow>(
                    @"SELECT h.[FromStatusCode],
                             h.[ToStatusCode],
                             h.[ActionCode],
                             h.[ActorRoleCode],
                             COALESCE(u.[FullName], CONCAT('User #', h.[ActorUserId])) AS [ActorName],
                             COALESCE(h.[Remarks], '') AS [Remarks],
                             h.[CreatedAt]
                      FROM [apc].[ApplicationStatusHistory] h
                      LEFT JOIN [apc].[AppUser] u ON u.[UserId] = h.[ActorUserId]
                      WHERE h.[ApplicationId] = {0}
                      ORDER BY h.[CreatedAt] DESC",
                    applicationId)
                .ToListAsync(ct);

            bool isOwner = header.ApplicantUserId == viewerUserId;
            var transitions = ApcWorkflowEngine.GetAvailableTransitions(header.StatusCode, viewerRoleCode, isOwner);

            return new FullApplicantDossierViewModel
            {
                ApplicationId = applicationId,
                CaseNumber = header.CaseNumber,
                StatusCode = header.StatusCode,
                FullName = applicant?.FullName ?? "N/A",
                EmployeeNumber = applicant?.EmployeeNumber ?? "N/A",
                Email = applicant?.Email ?? "N/A",
                Orcid = applicant?.Orcid ?? "Not provided",
                EmploymentCategory = applicant?.EmploymentCategory ?? "Permanent",
                BusinessUnitId = applicant?.BusinessUnitId.ToString() ?? "N/A",
                DepartmentId = applicant?.DepartmentId?.ToString() ?? "N/A",
                SiteId = applicant?.SiteId.ToString() ?? "N/A",
                OtherInstitutionName = applicant?.OtherInstitutionName,
                OtherInstitutionFundingOutcome = applicant?.OtherInstitutionFundingOutcome,
                DiscrepancyReported = applicant?.DiscrepancyReported,
                ManuscriptTitle = article?.ManuscriptTitle ?? "N/A",
                ManuscriptDoi = article?.ManuscriptDoi ?? "N/A",
                AcceptanceDate = article?.AcceptanceDate,
                ApplicantAuthorPosition = article?.ApplicantAuthorPosition ?? "N/A",
                NhlsAffiliationWording = article?.NhlsAffiliationWording ?? "N/A",
                ResearchEthicsReference = article?.ResearchEthicsReference ?? "N/A",
                AbstractText = article?.AbstractText ?? string.Empty,
                Authors = authors.Select(a => $"{a.SequenceNo}. {a.FullName} ({a.Affiliation}) - NHLS: {(a.IsNhls ? "Yes" : "No")}").ToList(),
                JournalName = journal?.JournalName ?? "N/A",
                PublisherName = journal?.PublisherName ?? "N/A",
                Issn = string.IsNullOrWhiteSpace(journal?.Eissn) ? (journal?.Issn ?? "N/A") : $"{journal?.Issn} / {journal?.Eissn}",
                JournalWebsite = journal?.WebsiteUrl ?? "N/A",
                IndexingClaims = journal?.IndexingClaims ?? "None",
                ScreeningOutcome = journal?.ScreeningOutcome ?? "Pending",
                WaiverRequested = journal?.WaiverRequested == true ? $"Yes ({journal.WaiverDetails})" : "No",
                InvoiceNumber = fee?.InvoiceNumber ?? "N/A",
                InvoiceDate = fee?.InvoiceDate,
                CurrencyCode = fee?.CurrencyCode ?? "ZAR",
                ApcAmount = fee?.ApcAmount ?? 0m,
                DiscountWaiverAmount = fee?.DiscountWaiverAmount ?? 0m,
                ConfirmedCofundingAmount = fee?.ConfirmedCofundingAmount ?? 0m,
                AmountRequested = fee?.AmountRequested ?? 0m,
                ExchangeRate = fee?.ExchangeRate,
                ZarEquivalent = fee?.ZarEquivalent,
                Attachments = attachments.Select(a => new DossierAttachmentItem
                {
                    DocumentTypeId = a.DocumentTypeId,
                    VersionId = a.VersionId,
                    FileName = a.FileName,
                    UploadedAt = a.UploadedAt
                }).ToList(),
                StatusHistory = history.Select(h => new DossierHistoryItem
                {
                    FromStatusCode = h.FromStatusCode,
                    ToStatusCode = h.ToStatusCode,
                    ActionCode = h.ActionCode,
                    ActorRoleCode = h.ActorRoleCode,
                    ActorName = h.ActorName,
                    Remarks = h.Remarks,
                    CreatedAt = h.CreatedAt
                }).ToList(),
                AvailableTransitions = transitions.ToList()
            };
        }

        private sealed class AppHeaderRow
        {
            public int ApplicationId { get; set; }
            public int ApplicantUserId { get; set; }
            public string CaseNumber { get; set; } = string.Empty;
            public string StatusCode { get; set; } = string.Empty;
        }

        private sealed class RawInboxRow
        {
            public int CaseMessageId { get; set; }
            public int ApplicationId { get; set; }
            public string CaseNumber { get; set; } = string.Empty;
            public int AuthorUserId { get; set; }
            public string AuthorName { get; set; } = string.Empty;
            public string Body { get; set; } = string.Empty;
            public bool IsConfidential { get; set; }
            public DateTime CreatedAt { get; set; }
            public bool IsRead { get; set; }
            public string ManuscriptTitle { get; set; } = string.Empty;
            public string StatusCode { get; set; } = string.Empty;
            public string StatusName { get; set; } = string.Empty;
            public string ApplicantName { get; set; } = string.Empty;
            public string ApplicantEmployeeNumber { get; set; } = string.Empty;
        }

        private sealed class DossierAttachmentRow
        {
            public int DocumentTypeId { get; set; }
            public int VersionId { get; set; }
            public string FileName { get; set; } = string.Empty;
            public DateTime? UploadedAt { get; set; }
        }
    }

    public sealed class DossierHistoryRow
    {
        public string? FromStatusCode { get; set; }
        public string ToStatusCode { get; set; } = string.Empty;
        public string ActionCode { get; set; } = string.Empty;
        public string ActorRoleCode { get; set; } = string.Empty;
        public string ActorName { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}