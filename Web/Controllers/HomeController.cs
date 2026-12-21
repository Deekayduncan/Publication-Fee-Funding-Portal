using Data.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Service.Attachments;
using Service.Identity;
using Service.Lookups;
using Service.LookUps;
using Service.Messaging;
using Service.Workflow;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Claims;
using System.Security.Policy;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Web.Models;

namespace Web.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly ApcDbContext _db;
        private readonly IPortalUserService _portalUsers;
        private readonly ILookupService _lookups;
        private readonly IDocumentService _documents;
        private readonly IInboxWorkflowService _workflow;

        private readonly JsonSerializerOptions _jsonOptions =
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private static readonly IReadOnlyList<SelectListItem> DefaultProvinces =
        [
            new("Eastern Cape", "Eastern Cape"),
            new("Free State", "Free State"),
            new("Gauteng", "Gauteng"),
            new("KwaZulu-Natal", "KwaZulu-Natal"),
            new("Limpopo", "Limpopo"),
            new("Mpumalanga", "Mpumalanga"),
            new("Northern Cape", "Northern Cape"),
            new("North West", "North West"),
            new("Western Cape", "Western Cape")
        ];

        private static readonly IReadOnlyList<SelectListItem> DefaultBusinessUnits =
        [
            new("NICD", "National Institute for Communicable Diseases (NICD)"),
            new("NHLS Laboratories", "NHLS Diagnostic Laboratories"),
            new("Academic Affairs & Research", "Academic Affairs & Research")
        ];

        public HomeController(
            ILogger<HomeController> logger,
            ApcDbContext db,
            IPortalUserService portalUsers,
            ILookupService lookups,
            IDocumentService documents,
            IInboxWorkflowService workflow)
        {
            _logger = logger;
            _db = db;
            _portalUsers = portalUsers;
            _lookups = lookups;
            _documents = documents;
            _workflow = workflow;
        }

        // ==========================================
        // ROLE RESOLUTION HELPER (SECTION 4)
        // ==========================================

        private string ResolveCurrentRoleCode()
        {
            var explicitRole = GetSessionValue("ActiveRoleCode")
                ?? GetSessionValue("UserType")
                ?? User.FindFirst(ClaimTypes.Role)?.Value
                ?? string.Empty;

            if (explicitRole.Contains("SystemAdmin", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.SystemAdmin;
            if (explicitRole.Contains("Auditor", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.Auditor;
            if (explicitRole.Contains("Finance", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.FinanceOfficer;
            if (explicitRole.Contains("ResearchManager", StringComparison.OrdinalIgnoreCase) ||
                explicitRole.Contains("NationalManager", StringComparison.OrdinalIgnoreCase) ||
                explicitRole.Contains("Reviewer", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.ResearchManager;
            if (explicitRole.Contains("AAR", StringComparison.OrdinalIgnoreCase) ||
                explicitRole.Contains("Admin", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.AarAdmin;
            if (explicitRole.Contains("HOD", StringComparison.OrdinalIgnoreCase) ||
                explicitRole.Contains("Manager", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.Hod;
            if (explicitRole.Contains("CoAuthor", StringComparison.OrdinalIgnoreCase)) return ApcRoleCodes.CoAuthor;

            return ApcRoleCodes.Applicant;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SwitchRole(string roleCode, string? returnUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(roleCode) && HttpContext.Session.IsAvailable)
            {
                HttpContext.Session.SetString("ActiveRoleCode", roleCode.Trim());
            }
            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? Redirect(returnUrl)
                : RedirectToAction(nameof(Inbox));
        }

        // ==========================================
        // GET: HOME / MY APPLICATIONS
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Index(
            string? query = null,
            string? employeeNumber = null,
            int? applicationId = null,
            bool edit = false,
            CancellationToken cancellationToken = default)
        {
            var (_, currentRoleCode) = ResolveCurrentUserContext();
            if (!string.Equals(currentRoleCode, ApcRoleCodes.Applicant, StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction(nameof(Inbox), "Home");
            }
            var newApplication = new ApplicantProfileViewModel();

            await PopulateReferenceListsAsync(newApplication, cancellationToken);
            await PopulateKnownUserDetailsAsync(newApplication, employeeNumber, cancellationToken);
            await PopulateNavBadgeAsync(newApplication, cancellationToken);

            var targetId = applicationId ?? (TempData["SavedApplicationId"] is int id ? id : (int?)null);
            if (targetId is > 0)
            {
                newApplication.ApplicationId = targetId.Value;
                await PopulateExistingApplicationAsync(newApplication, targetId.Value, cancellationToken);
            }

            ViewBag.NewApplication = newApplication;
            ViewBag.SearchQuery = query;
            ViewBag.ShowForm = edit || (targetId is > 0);

            var records = await LoadApplicationRecordsAsync(query, cancellationToken);
            return View(records);
        }

        // ==========================================
        // INBOX / MESSAGES WITH FULL APPLICANT DOSSIER
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Inbox(
            int? applicationId = null,
            string? filter = "all",
            string? query = null,
            CancellationToken cancellationToken = default)
        {
            var probe = new ApplicantProfileViewModel();
            await PopulateKnownUserDetailsAsync(probe, null, cancellationToken);
            int userId = await ResolveAppUserIdAsync(probe, cancellationToken);
            string roleCode = ResolveCurrentRoleCode();

            var model = await _workflow.GetInboxWithFullDossierAsync(
                userId,
                roleCode,
                applicationId,
                filter,
                query,
                cancellationToken);

            ViewBag.UnreadMessageCount = model.UnreadCount;
            ViewBag.ActiveRoleCode = roleCode;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TransitionApplication(
            int applicationId,
            string actionCode,
            string? remarks,
            bool hasConflictOfInterest = false,
            string? conflictDetails = null,
            decimal? approvedAmountZar = null,
            string? paymentReference = null,
            CancellationToken cancellationToken = default)
        {
            var probe = new ApplicantProfileViewModel();
            await PopulateKnownUserDetailsAsync(probe, null, cancellationToken);
            int actorUserId = await ResolveAppUserIdAsync(probe, cancellationToken);
            string actorRoleCode = ResolveCurrentRoleCode();

            var result = await _workflow.ExecuteTransitionAsync(
                applicationId,
                actionCode,
                actorUserId,
                actorRoleCode,
                remarks,
                hasConflictOfInterest,
                conflictDetails,
                approvedAmountZar,
                paymentReference,
                cancellationToken);

            if (result.Succeeded)
                TempData["SuccessMessage"] = result.Message;
            else
                TempData["ErrorMessage"] = result.Message;

            return RedirectToAction(nameof(Inbox), new { applicationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendMessage(
            int applicationId,
            string body,
            bool isConfidential = false,
            CancellationToken cancellationToken = default)
        {
            if (applicationId <= 0 || string.IsNullOrWhiteSpace(body))
            {
                TempData["ErrorMessage"] = "Please select an application and enter a message.";
                return RedirectToAction(nameof(Inbox), new { applicationId });
            }

            var probe = new ApplicantProfileViewModel();
            await PopulateKnownUserDetailsAsync(probe, null, cancellationToken);
            int userId = await ResolveAppUserIdAsync(probe, cancellationToken);
            string roleCode = ResolveCurrentRoleCode();

            bool allowConf = isConfidential && roleCode != ApcRoleCodes.Applicant;
            await _workflow.SendDirectMessageAsync(applicationId, userId, body, allowConf, cancellationToken);

            TempData["SuccessMessage"] = "Message sent to application thread.";
            return RedirectToAction(nameof(Inbox), new { applicationId });
        }

        [HttpGet]
        public async Task<IActionResult> GetUnreadMessageCount(CancellationToken cancellationToken = default)
        {
            try
            {
                var probe = new ApplicantProfileViewModel();
                int userId = await ResolveAppUserIdAsync(probe, cancellationToken);
                int unread = await _workflow.GetUnreadCountAsync(userId, ResolveCurrentRoleCode(), cancellationToken);
                return Ok(new { unreadCount = unread });
            }
            catch
            {
                return Ok(new { unreadCount = 0 });
            }
        }

        private async Task PopulateNavBadgeAsync(ApplicantProfileViewModel model, CancellationToken ct)
        {
            try
            {
                int userId = await ResolveAppUserIdAsync(model, ct);
                string roleCode = ResolveCurrentRoleCode();
                ViewBag.UnreadMessageCount = await _workflow.GetUnreadCountAsync(userId, roleCode, ct);
                ViewBag.ActiveRoleCode = roleCode;
            }
            catch
            {
                ViewBag.UnreadMessageCount = 0;
                ViewBag.ActiveRoleCode = ResolveCurrentRoleCode();
            }
        }

        // ==========================================
        // POST: SUBMIT 
        // ==========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = ApcRoleCodes.Applicant)]
        public async Task<IActionResult> SubmitApplication(int applicationId, CancellationToken cancellationToken = default)
        {
            try
            {
                var (currentUserId, currentRoleCode) = ResolveCurrentUserContext();

                if (currentUserId <= 0)
                {
                    TempData["ErrorMessage"] = "Your session has expired. Please sign in again.";
                    return RedirectToAction("Login", "Account");
                }

                if (!string.Equals(currentRoleCode, ApcRoleCodes.Applicant, StringComparison.OrdinalIgnoreCase))
                {
                    TempData["ErrorMessage"] = $"Role '{currentRoleCode}' is not permitted to submit applications.";
                    return RedirectToAction(nameof(Index), "Home");
                }

                var application = await _db.Applications
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.ApplicationId == applicationId, CancellationToken.None);

                if (application is null)
                {
                    TempData["ErrorMessage"] = $"Application #{applicationId} was not found.";
                    return RedirectToAction(nameof(Index), "Home");
                }

                bool isOwner = application.ApplicantUserId == currentUserId || application.CreatedByUserId == currentUserId;
                if (!isOwner)
                {
                    TempData["ErrorMessage"] = "You are not authorized to submit an application owned by another user.";
                    return RedirectToAction(nameof(Index), "Home");
                }

                // Look up current status code from [apc].[ApplicationStatus]
                var currentStatusCode = await _db.Database
                    .SqlQueryRaw<string>(
                        @"SELECT TOP (1) COALESCE([Code], 'Draft') AS [Value]
                  FROM [apc].[ApplicationStatus]
                  WHERE [StatusId] = {0}",
                        application.StatusId)
                    .FirstOrDefaultAsync(CancellationToken.None) ?? ApcStatusCodes.Draft;

                // Verify transition against ApcWorkflowEngine rules (Draft -> Submitted for Applicant owner)
                var transitionRule = ApcWorkflowEngine
                    .GetAvailableTransitions(currentStatusCode, currentRoleCode, isApplicantOwner: true)
                    .FirstOrDefault(r => string.Equals(r.ActionCode, ApcActionCodes.Submit, StringComparison.OrdinalIgnoreCase));

                if (transitionRule is null)
                {
                    TempData["ErrorMessage"] = $"Cannot submit application #{applicationId} from status '{currentStatusCode}'.";
                    return RedirectToAction(nameof(Index), "Home");
                }

                // Execute workflow transition, status update, case numbering, lock, and Inbox message
                var result = await _workflow.ExecuteTransitionAsync(
                    applicationId: applicationId,
                    actionCode: ApcActionCodes.Submit,
                    actorUserId: currentUserId,
                    actorRoleCode: currentRoleCode,
                    remarks: null,
                    ct: CancellationToken.None);

                if (!result.Succeeded)
                {
                    TempData["ErrorMessage"] = result.Message;
                    return RedirectToAction(nameof(Index), "Home");
                }

                TempData["SuccessMessage"] = string.IsNullOrWhiteSpace(result.CaseNumber)
                    ? result.Message
                    : $"{result.Message} (Case #: {result.CaseNumber})";

                return RedirectToAction(nameof(Inbox), "Home", new { applicationId });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new EmptyResult();
            }
        }
        private (int UserId, string RoleCode) ResolveCurrentUserContext()
        {
            var rawUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? User.FindFirstValue("UserId")
                            ?? HttpContext.Session.GetString("UserId");

            int.TryParse(rawUserId, out var userId);

            var roleCode = User.FindFirstValue(ClaimTypes.Role)
                           ?? User.FindFirstValue("RoleCode")
                           ?? HttpContext.Session.GetString("RoleCode")
                           ?? ApcRoleCodes.Applicant;

            return (userId, roleCode);
        }
        // ==========================================
        // POST: SAVE DRAFT OR SUBMIT (STEP 2 -> STEP 4)
        // ==========================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(30 * 1024 * 1024)]
        public async Task<IActionResult> SaveApplication(
           ApplicantProfileViewModel model,
           string? submitAction = "SaveDraft",
           CancellationToken cancellationToken = default)
        {
            await PopulateReferenceListsAsync(model, cancellationToken);
            await PopulateKnownUserDetailsAsync(model, model.EmployeeNumber, cancellationToken);
            await PopulateNavBadgeAsync(model, cancellationToken);

            if (model.ApplicationId is > 0)
            {
                await LoadSavedAttachmentsAsync(model, model.ApplicationId.Value, cancellationToken);
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(kvp => kvp.Value?.Errors.Count > 0)
                    .SelectMany(kvp => kvp.Value!.Errors.Select(e =>
                        $"{kvp.Key}: {(string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage)}"))
                    .ToList();

                ViewBag.ValidationErrors = errors;
                ViewBag.ErrorToastMessage = errors.FirstOrDefault() ?? "Please correct the highlighted fields and try again.";
                ViewBag.ShowForm = true;
                ViewBag.NewApplication = model;
                return View("Index", await LoadApplicationRecordsAsync(null, cancellationToken));
            }

            try
            {
                // Use CancellationToken.None for transactional DB writes so a client abort doesn't throw TaskCanceledException mid-save
                var writeToken = CancellationToken.None;

                int userId = await ResolveAppUserIdAsync(model, writeToken);
                DateTime nowUtc = DateTime.UtcNow;

                await using var tx = await _db.Database.BeginTransactionAsync(writeToken);

                int applicationId = model.ApplicationId is > 0
                    ? model.ApplicationId.Value
                    : await EnsureApplicationHeaderAsync(model, userId, nowUtc, writeToken);
                model.ApplicationId = applicationId;

                await SaveSectionAAsync(applicationId, userId, model, nowUtc, writeToken);
                await SaveSectionBAsync(applicationId, userId, model, nowUtc, writeToken);
                await SaveSectionCAsync(applicationId, userId, model, nowUtc, writeToken);
                await SaveSectionDAsync(applicationId, userId, model, nowUtc, writeToken);
                await SaveDeclarationAsync(applicationId, userId, model, nowUtc, writeToken);

                await _db.SaveChangesAsync(writeToken);

                var sectionFFiles = new Dictionary<int, IFormFile?>
                {
                    [SectionFDocumentTypes.ProofOfAcceptance] = model.ProofOfAcceptanceFile,
                    [SectionFDocumentTypes.PublisherInvoiceQuotation] = model.PublisherInvoiceQuotationFile,
                    [SectionFDocumentTypes.ManuscriptOrAcceptedVersion] = model.ManuscriptFile,
                    [SectionFDocumentTypes.JournalEvidence] = model.JournalEvidenceFile,
                    [SectionFDocumentTypes.HodEndorsement] = model.HodEndorsementFile,
                    [SectionFDocumentTypes.OtherFundingWaiverEvidence] = model.OtherFundingWaiverEvidenceFile,
                    [SectionFDocumentTypes.AdditionalSupportingDocument] = model.AdditionalSupportingDocumentFile
                };

                await _documents.SaveApplicationDocumentsAsync(applicationId, sectionFFiles, userId, writeToken);

                await _db.Database.ExecuteSqlRawAsync(
                    @"UPDATE [apc].[Application]
              SET [ModifiedByUserId] = {0},
                  [LastSavedAt] = {1}
              WHERE [ApplicationId] = {2}",
                    [userId, nowUtc, applicationId],
                    writeToken);

                await tx.CommitAsync(writeToken);

                // If user clicked "Submit" or "Resubmit", run Step 3 validation, Step 4 Case # & route to AAR Admin Inbox
                if (string.Equals(submitAction, ApcActionCodes.Submit, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(submitAction, ApcActionCodes.Resubmit, StringComparison.OrdinalIgnoreCase))
                {
                    var transition = await _workflow.ExecuteTransitionAsync(
                        applicationId,
                        submitAction!,
                        userId,
                        ResolveCurrentRoleCode(),
                        remarks: null,
                        ct: writeToken);

                    if (!transition.Succeeded)
                    {
                        TempData["ErrorMessage"] = $"Application #{applicationId} saved as Draft, but submission stopped: {transition.Message}";
                        return RedirectToAction(nameof(Index), new { applicationId, edit = true });
                    }

                    TempData["SuccessMessage"] = $"{transition.Message} Dispatched to AAR Administrator Inbox.";
                    return RedirectToAction(nameof(Inbox), new { applicationId });
                }

                TempData["SuccessMessage"] = $"Application #{applicationId} (Sections A–F) saved as Draft.";
                return RedirectToAction(nameof(Index));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new EmptyResult();
            }
            catch (Exception ex)
            {
                var detail = GetDeepExceptionMessage(ex);
                _logger.LogError(ex, "Error saving application for {EmployeeNumber}: {Detail}", model.EmployeeNumber, detail);

                ViewBag.ErrorToastMessage = string.IsNullOrWhiteSpace(detail)
                    ? "Could not save application. Please try again."
                    : detail;
                ViewBag.ShowForm = true;
                ViewBag.NewApplication = model;
                return View("Index", await LoadApplicationRecordsAsync(null, CancellationToken.None));
            }
        }
        [HttpGet]
        public async Task<IActionResult> DownloadDocument(int versionId, CancellationToken cancellationToken = default)
        {
            var doc = await _documents.OpenDocumentAsync(versionId, forceDownload: true, cancellationToken);
            if (doc is null) return NotFound();
            return File(doc.Stream, doc.ContentType, doc.FileName);
        }

        [HttpGet]
        public async Task<IActionResult> ViewApplication(int applicationId, CancellationToken cancellationToken = default)
        {
            var model = new ApplicantProfileViewModel { ApplicationId = applicationId };

            await PopulateReferenceListsAsync(model, cancellationToken);
            await PopulateKnownUserDetailsAsync(model, null, cancellationToken);
            await PopulateExistingApplicationAsync(model, applicationId, cancellationToken);
            await PopulateNavBadgeAsync(model, cancellationToken);

            ViewBag.NewApplication = model;
            ViewBag.ShowForm = true;
            ViewBag.ReadOnlyView = true;

            return View("Index", await LoadApplicationRecordsAsync(null, cancellationToken));
        }

        // ==========================================
        // REMAINING HELPERS (USER RESOLUTION, SECTIONS A-D, TABLE HYDRATION)
        // ==========================================

        private async Task<int> ResolveAppUserIdAsync(ApplicantProfileViewModel model, CancellationToken cancellationToken)
        {
            if (model.SavedByUserId is > 0) return model.SavedByUserId.Value;

            if (int.TryParse(GetSessionValue("AppUserId") ?? GetSessionValue("UserId"), out var sessionUserId) && sessionUserId > 0)
                return sessionUserId;

            var claimUserId = User.FindFirst("UserId")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(claimUserId, out var parsedClaimUserId) && parsedClaimUserId > 0)
                return parsedClaimUserId;

            if (model.EmployeeRid is > 0) return model.EmployeeRid.Value;

            var email = model.NhlsEmail?.Trim();
            if (!string.IsNullOrWhiteSpace(email))
            {
                var foundId = await _db.Database
                    .SqlQueryRaw<int>(
                        @"SELECT TOP (1) [UserId] AS [Value]
                          FROM [apc].[AppUser]
                          WHERE LOWER(LTRIM(RTRIM([Email]))) = LOWER({0})",
                        email)
                    .FirstOrDefaultAsync(cancellationToken);

                if (foundId > 0) return foundId;
            }

            var anyUserId = await _db.Database
                .SqlQueryRaw<int>(@"SELECT TOP (1) [UserId] AS [Value] FROM [apc].[AppUser] ORDER BY [UserId] ASC")
                .FirstOrDefaultAsync(cancellationToken);

            if (anyUserId > 0) return anyUserId;

            throw new InvalidOperationException("Unable to resolve authenticated [apc].[AppUser].[UserId].");
        }

        private static string GetDeepExceptionMessage(Exception ex)
        {
            var current = ex;
            while (current.InnerException is not null) current = current.InnerException;
            return current.Message;
        }

        private async Task<List<ApplicantProfileViewModel>> LoadApplicationRecordsAsync(string? query, CancellationToken cancellationToken)
        {
            var list = new List<ApplicantProfileViewModel>();
            try
            {
                var (currentUserId, currentRoleCode) = ResolveCurrentUserContext();

                // Only RoleId = 1 (Applicant) sees their own applications here.
                // Any other role (or unauthenticated user) gets an empty list ("No application").
                if (currentUserId <= 0 || !string.Equals(currentRoleCode, ApcRoleCodes.Applicant, StringComparison.OrdinalIgnoreCase))
                {
                    return list;
                }

                var buRows = await _db.Database.SqlQueryRaw<IdNameRow>(
                    @"SELECT [BusinessUnitId] AS [Id], COALESCE(NULLIF(LTRIM(RTRIM([Name])), ''), CAST([BusinessUnitId] AS NVARCHAR(50))) AS [Name] FROM [apc].[BusinessUnit]")
                    .ToListAsync(cancellationToken);
                var buNames = buRows.ToDictionary(r => r.Id, r => r.Name);

                var statusRows = await _db.Database.SqlQueryRaw<IdNameRow>(
                    @"SELECT [StatusId] AS [Id], COALESCE(NULLIF(LTRIM(RTRIM([Name])), ''), 'Draft') AS [Name] FROM [apc].[ApplicationStatus]")
                    .ToListAsync(cancellationToken);
                var statusNames = statusRows.ToDictionary(r => r.Id, r => r.Name);

                // Filter strictly to applications belonging to this logged-in Applicant
                var headers = await _db.Applications
                    .AsNoTracking()
                    .Where(a => a.ApplicantUserId == currentUserId || a.CreatedByUserId == currentUserId)
                    .OrderByDescending(a => a.ApplicationId)
                    .ToListAsync(cancellationToken);

                if (headers.Count == 0)
                {
                    return list;
                }

                var applicationIds = headers.Select(a => a.ApplicationId).ToList();

                var applicants = (await _db.ApplicationApplicants
                        .AsNoTracking()
                        .Where(x => applicationIds.Contains(x.ApplicationId))
                        .OrderByDescending(x => x.IsCurrent)
                        .ThenByDescending(x => x.VersionNo)
                        .ToListAsync(cancellationToken))
                    .GroupBy(x => x.ApplicationId)
                    .ToDictionary(g => g.Key, g => g.First());

                var articles = (await _db.ApplicationArticles
                        .AsNoTracking()
                        .Where(x => applicationIds.Contains(x.ApplicationId))
                        .OrderByDescending(x => x.IsCurrent)
                        .ThenByDescending(x => x.VersionNo)
                        .ToListAsync(cancellationToken))
                    .GroupBy(x => x.ApplicationId)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var app in headers)
                {
                    applicants.TryGetValue(app.ApplicationId, out var applicant);
                    articles.TryGetValue(app.ApplicationId, out var article);

                    var empNo = applicant?.EmployeeNumber ?? string.Empty;
                    var fullName = applicant?.FullName ?? string.Empty;
                    var email = applicant?.Email ?? string.Empty;
                    var buDisplay = applicant?.BusinessUnitId is > 0 && buNames.TryGetValue(applicant.BusinessUnitId.Value, out var bn) ? bn : string.Empty;
                    var statusDisplay = statusNames.TryGetValue(app.StatusId, out var sn) ? sn : "Draft";

                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        var q = query.Trim();
                        if (!app.ApplicationId.ToString().Contains(q, StringComparison.OrdinalIgnoreCase) &&
                            !empNo.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                            !fullName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                            !statusDisplay.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                            !(article?.ManuscriptTitle?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
                            continue;
                    }

                    list.Add(new ApplicantProfileViewModel
                    {
                        ApplicationId = app.ApplicationId,
                        EmployeeNumber = empNo,
                        FullName = fullName,
                        BusinessUnitId = buDisplay,
                        NhlsEmail = email,
                        ManuscriptTitle = article?.ManuscriptTitle ?? string.Empty,
                        ManuscriptStatus = statusDisplay
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load application records.");
            }
            return list;
        }

        private sealed class IdNameRow { public int Id { get; set; } public string Name { get; set; } = string.Empty; }
        private sealed class SavedAttachmentRow { public int DocumentTypeId { get; set; } public int VersionId { get; set; } public string FileName { get; set; } = string.Empty; public DateTime? UploadedAt { get; set; } }
        private sealed class BusinessUnitRow { public int BusinessUnitId { get; set; } public string Code { get; set; } = string.Empty; public string Name { get; set; } = string.Empty; }
        private sealed class SiteRow
        {
            public int SiteId { get; set; }
            public string Code { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Province { get; set; } = string.Empty;
        }
        private sealed class CostCentreRow
        {
            public int CostCentreId { get; set; }
            public string Code { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string FundCode { get; set; } = string.Empty;
        }
        private async Task PopulateExistingApplicationAsync(ApplicantProfileViewModel model, int applicationId, CancellationToken cancellationToken)
        {
            var header = await _db.Applications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == applicationId, cancellationToken);
            if (header is not null)
            {
                model.ApplicationId = header.ApplicationId;
                model.FundingCallId = header.FundingCallId;
            }

            var appRow = await _db.ApplicationApplicants.AsNoTracking()
                .Where(aa => aa.ApplicationId == applicationId)
                .OrderByDescending(aa => aa.IsCurrent).ThenByDescending(aa => aa.VersionNo)
                .FirstOrDefaultAsync(cancellationToken);

            if (appRow is not null)
            {
                model.EmployeeNumber = appRow.EmployeeNumber;
                model.FullName = appRow.FullName;
                model.NhlsEmail = appRow.Email;
                model.BusinessUnitId = appRow.BusinessUnitId.ToString();
                model.DepartmentId = appRow.DepartmentId?.ToString() ?? string.Empty;
                model.ProvinceSiteId = appRow.SiteId.ToString();
                model.PositionId = appRow.PositionId ?? 0;
                model.ManagerHodId = appRow.ManagerUserId?.ToString() ?? string.Empty;
                model.Orcid = appRow.Orcid ?? string.Empty;
                model.EmploymentCategory = appRow.EmploymentCategory;
                model.OtherInstitutionName = appRow.OtherInstitutionName;
                model.OtherInstitutionFundingOutcome = appRow.OtherInstitutionFundingOutcome;
                model.DiscrepancyNote = appRow.DiscrepancyReported;
            }

            var article = await _db.ApplicationArticles.AsNoTracking()
                .Where(ar => ar.ApplicationId == applicationId)
                .OrderByDescending(ar => ar.IsCurrent).ThenByDescending(ar => ar.VersionNo)
                .FirstOrDefaultAsync(cancellationToken);

            if (article is not null)
            {
                model.ManuscriptTitle = article.ManuscriptTitle ?? string.Empty;
                model.PublicationType = article.PublicationTypeValueId?.ToString() ?? string.Empty;
                model.AbstractSummary = article.AbstractText ?? string.Empty;
                model.ManuscriptReferenceDoi = article.ManuscriptDoi;
                model.ManuscriptStatus = article.ManuscriptStatusValueId.ToString();
                model.AcceptanceDate = article.AcceptanceDate;
                model.ApplicantAuthorPosition = article.ApplicantAuthorPosition ?? string.Empty;
                model.NhlsAffiliationWording = article.NhlsAffiliationWording ?? string.Empty;
                model.ResearchEthicsReference = article.ResearchEthicsReference;
            }

            var authors = await _db.Authors.AsNoTracking()
                .Where(au => au.ApplicationId == applicationId && au.IsCurrent)
                .OrderBy(au => au.SequenceNo)
                .ToListAsync(cancellationToken);

            if (authors.Count > 0)
            {
                model.AuthorsSummary = string.Join(Environment.NewLine,
                    authors.Select(au => $"{au.SequenceNo}. {au.FullName} | {au.Affiliation} | {(au.IsNhls ? "Yes" : "No")} | {au.Contribution}"));
            }

            var journal = await _db.ApplicationJournals.AsNoTracking()
                .Where(j => j.ApplicationId == applicationId)
                .OrderByDescending(j => j.IsCurrent).ThenByDescending(j => j.VersionNo)
                .FirstOrDefaultAsync(cancellationToken);

            if (journal is not null)
            {
                model.JournalName = journal.JournalName ?? string.Empty;
                model.PublisherName = journal.PublisherName ?? string.Empty;
                model.IssnOrEissn = string.IsNullOrWhiteSpace(journal.Eissn) ? journal.Issn : $"{journal.Issn} / {journal.Eissn}";
                model.JournalWebsite = journal.WebsiteUrl ?? string.Empty;
                model.OpenAccessModel = journal.OpenAccessModelValueId?.ToString() ?? string.Empty;
                model.IndexingClaims = string.IsNullOrWhiteSpace(journal.IndexingClaims)
                    ? new List<string>()
                    : journal.IndexingClaims.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                model.JournalScreeningOutcome = journal.ScreeningOutcome;
                model.WaiverDiscountRequested = journal.WaiverRequested ? "Yes" : "No";
                model.WaiverDiscountDetails = journal.WaiverDetails;
            }

            var fee = await _db.ApplicationFees.AsNoTracking()
                .Where(f => f.ApplicationId == applicationId)
                .OrderByDescending(f => f.IsCurrent).ThenByDescending(f => f.VersionNo)
                .FirstOrDefaultAsync(cancellationToken);

            if (fee is not null)
            {
                model.InvoiceQuotationNumber = fee.InvoiceNumber ?? string.Empty;
                model.InvoiceQuotationDate = fee.InvoiceDate;
                model.ApcAmount = fee.ApcAmount;
                model.CurrencyCode = fee.CurrencyCode ?? string.Empty;
                model.VatTaxIncluded = fee.VatIncluded == true ? "Yes" : (fee.VatIncluded == false ? "No" : string.Empty);
                model.DiscountWaiverAmount = fee.DiscountWaiverAmount;
                model.OtherConfirmedFundingAmount = fee.ConfirmedCofundingAmount;
                model.AmountRequestedFromNhls = fee.AmountRequested;
                model.ExchangeRate = fee.ExchangeRate;
                model.ExchangeRateSource = fee.ExchangeRateSource ?? string.Empty;
                model.ExchangeRateDate = fee.ExchangeRateDate;
                model.ZarEquivalent = fee.ZarEquivalent;
                model.ProposedCostCentreFund = fee.CostCentreId > 0 ? fee.CostCentreId.ToString() : string.Empty;
            }

            await LoadSavedAttachmentsAsync(model, applicationId, cancellationToken);
        }

        private async Task LoadSavedAttachmentsAsync(ApplicantProfileViewModel model, int applicationId, CancellationToken cancellationToken)
        {
            model.SavedAttachments ??= new List<ApplicantProfileViewModel.SavedAttachmentItem>();
            var rows = await _db.Database
                .SqlQueryRaw<SavedAttachmentRow>(
                    @"SELECT att.[DocumentTypeId], ver.[AttachmentVersionId] AS [VersionId], ver.[FileName], ver.[UploadedAt]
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
                .ToListAsync(cancellationToken);

            model.SavedAttachments = rows.Select(r => new ApplicantProfileViewModel.SavedAttachmentItem
            {
                DocumentTypeId = r.DocumentTypeId,
                VersionId = r.VersionId,
                FileName = r.FileName,
                UploadedAt = r.UploadedAt
            }).ToList();
        }

        private async Task<int> EnsureApplicationHeaderAsync(
              ApplicantProfileViewModel model,
              int userId,
              DateTime nowUtc,
              CancellationToken ct)
        {
            var dbToken = CancellationToken.None;

            int fundingCallId = model.FundingCallId is > 0
                ? model.FundingCallId.Value
                : await _db.Database
                    .SqlQueryRaw<int>(@"SELECT TOP (1) [FundingCallId] AS [Value] FROM [apc].[FundingCall] ORDER BY [FundingCallId] DESC")
                    .FirstOrDefaultAsync(dbToken);

            int statusId = await _db.Database
                .SqlQueryRaw<int>(@"SELECT TOP (1) [StatusId] AS [Value] FROM [apc].[ApplicationStatus] WHERE [Code] = 'Draft' ORDER BY [StatusId] ASC")
                .FirstOrDefaultAsync(dbToken);
            if (statusId <= 0) statusId = 1;

            var header = new ApplicationHeaderEntity
            {
                FundingCallId = fundingCallId,
                StatusId = statusId,
                ApplicantUserId = userId,
                CreatedByUserId = userId,
                ModifiedByUserId = userId,
                CreatedAt = nowUtc,
                LastSavedAt = nowUtc
            };

            _db.Applications.Add(header);
            await _db.SaveChangesAsync(dbToken);
            return header.ApplicationId;
        }
        private async Task SaveSectionAAsync(int applicationId, int userId, ApplicantProfileViewModel model, DateTime nowUtc, CancellationToken ct)
        {
            int businessUnitId = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) [BusinessUnitId] AS [Value]
                      FROM [apc].[BusinessUnit]
                      WHERE [IsActive] = 1
                      ORDER BY CASE WHEN [BusinessUnitId] = {0} THEN 0 ELSE 1 END, [BusinessUnitId]",
                    model.BusinessUnitFkId ?? 0)
                .FirstAsync(ct);

            int siteId = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) [SiteId] AS [Value]
                      FROM [apc].[Site]
                      WHERE [IsActive] = 1
                      ORDER BY CASE WHEN [SiteId] = {0} THEN 0 ELSE 1 END, [SiteId]",
                    model.SiteId ?? 0)
                .FirstAsync(ct);

            int? validDepartmentId = null;
            if (model.DepartmentFkId is > 0)
            {
                var exists = await _db.Database
                    .SqlQueryRaw<int>(
                        @"SELECT TOP (1) [DepartmentId] AS [Value]
                          FROM [apc].[Department]
                          WHERE [DepartmentId] = {0}",
                        model.DepartmentFkId.Value)
                    .FirstOrDefaultAsync(ct);

                if (exists > 0)
                    validDepartmentId = exists;
            }

            if (validDepartmentId is null or <= 0 && !string.IsNullOrWhiteSpace(model.Department))
            {
                var deptCode = model.DepartmentRid?.ToString()
                    ?? GetSessionValue("DepartmentRid")
                    ?? (string.IsNullOrWhiteSpace(model.DepartmentId) ? null : model.DepartmentId.Trim());
                var deptName = model.Department.Trim();

                var existingId = await _db.Database
                    .SqlQueryRaw<int>(
                        @"SELECT TOP (1) [DepartmentId] AS [Value]
                          FROM [apc].[Department]
                          WHERE LOWER(LTRIM(RTRIM([Name]))) = LOWER({0})
                             OR ({1} IS NOT NULL AND [Code] = {1})",
                        deptName,
                        deptCode)
                    .FirstOrDefaultAsync(ct);

                if (existingId > 0)
                {
                    validDepartmentId = existingId;
                }
                else
                {
                    var conn = _db.Database.GetDbConnection();
                    if (conn.State != System.Data.ConnectionState.Open)
                        await conn.OpenAsync(ct);

                    await using var cmd = conn.CreateCommand();
                    cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                    cmd.CommandText = @"
                        INSERT INTO [apc].[Department] ([BusinessUnitId], [Code], [Name], [IsActive])
                        VALUES (@BusinessUnitId, @Code, @Name, 1);
                        SELECT CAST(SCOPE_IDENTITY() AS int);";

                    var pBu = cmd.CreateParameter();
                    pBu.ParameterName = "@BusinessUnitId";
                    pBu.Value = businessUnitId;
                    cmd.Parameters.Add(pBu);

                    var pCode = cmd.CreateParameter();
                    pCode.ParameterName = "@Code";
                    pCode.Value = string.IsNullOrWhiteSpace(deptCode) ? DBNull.Value : deptCode;
                    cmd.Parameters.Add(pCode);

                    var pName = cmd.CreateParameter();
                    pName.ParameterName = "@Name";
                    pName.Value = deptName;
                    cmd.Parameters.Add(pName);

                    var scalar = await cmd.ExecuteScalarAsync(ct);
                    if (scalar is not null && scalar != DBNull.Value && Convert.ToInt32(scalar) is var insertedId && insertedId > 0)
                        validDepartmentId = insertedId;
                }
            }

            int nextVer = await NextVersionAsync(
                _db.ApplicationApplicants.Where(x => x.ApplicationId == applicationId),
                x => x.VersionNo,
                x => x.IsCurrent = false,
                ct);

            _db.ApplicationApplicants.Add(new ApplicationApplicantEntity
            {
                ApplicationId = applicationId,
                VersionNo = nextVer,
                IsCurrent = true,
                EmployeeNumber = model.EmployeeNumber.Trim(),
                FullName = model.FullName.Trim(),
                Email = model.NhlsEmail.Trim(),
                BusinessUnitId = businessUnitId,
                DepartmentId = validDepartmentId,
                SiteId = siteId,
                PositionId = model.PositionId,
                ManagerUserId = model.ManagerUserId,
                Orcid = string.IsNullOrWhiteSpace(model.Orcid) ? null : model.Orcid.Trim(),
                EmploymentCategory = string.IsNullOrWhiteSpace(model.EmploymentCategory) ? "Permanent" : model.EmploymentCategory.Trim(),
                OtherInstitutionName = model.OtherInstitutionName,
                OtherInstitutionFundingOutcome = model.OtherInstitutionFundingOutcome,
                DiscrepancyReported = model.DiscrepancyNote,
                SavedAt = nowUtc,
                SavedByUserId = userId
            });
        }

        private async Task SaveSectionBAsync(int applicationId, int userId, ApplicantProfileViewModel model, DateTime nowUtc, CancellationToken ct)
        {
            int statusValId = await _db.Database.SqlQueryRaw<int>(
                @"SELECT TOP (1) [ReferenceValueId] AS [Value]
          FROM [apc].[ReferenceValue]
          WHERE [IsActive] = 1
          ORDER BY CASE WHEN [ReferenceValueId] = {0} THEN 0 ELSE 1 END, [ReferenceValueId]",
                model.ManuscriptStatusValueId ?? 0).FirstAsync(ct);

            int nextVer = await NextVersionAsync(
                _db.ApplicationArticles.Where(x => x.ApplicationId == applicationId),
                x => x.VersionNo,
                x => x.IsCurrent = false,
                ct);

            _db.ApplicationArticles.Add(new ApplicationArticleEntity
            {
                ApplicationId = applicationId,
                VersionNo = nextVer,
                IsCurrent = true,
                ManuscriptTitle = model.ManuscriptTitle.Trim(),
                ManuscriptTitleKey = new string(model.ManuscriptTitle.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()),
                PublicationTypeValueId = model.PublicationTypeValueId,
                AbstractText = model.AbstractSummary,
                ManuscriptDoi = model.ManuscriptReferenceDoi,
                ManuscriptStatusValueId = statusValId,
                AcceptanceDate = model.AcceptanceDate,
                ApplicantAuthorPosition = model.ApplicantAuthorPosition,
                NhlsAffiliationWording = model.NhlsAffiliationWording,
                ResearchEthicsReference = model.ResearchEthicsReference,
                SavedAt = nowUtc,
                SavedByUserId = userId
            });

            int nextAuthorVer = await NextVersionAsync(
                _db.Authors.Where(x => x.ApplicationId == applicationId),
                x => x.VersionNo,
                x => x.IsCurrent = false,
                ct);

            var authors = (model.Authors ?? [])
                .Where(a => !string.IsNullOrWhiteSpace(a.FullName))
                .ToList();

            if (authors.Count == 0 && !string.IsNullOrWhiteSpace(model.AuthorsSummary))
            {
                var lines = model.AuthorsSummary.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    var p = lines[i].Split('|', StringSplitOptions.TrimEntries);
                    authors.Add(new AuthorInputModel
                    {
                        FullName = p.Length > 0 ? p[0] : model.FullName.Trim(),
                        Affiliation = p.Length > 1 ? p[1] : null,
                        IsNhls = p.Length > 2 && p[2].Equals("Yes", StringComparison.OrdinalIgnoreCase),
                        IsCorresponding = i == 0,
                        Contribution = p.Length > 4 ? p[4] : (p.Length > 3 ? p[3] : null),
                        Email = i == 0 ? model.NhlsEmail.Trim() : null
                    });
                }
            }

            for (int i = 0; i < authors.Count; i++)
            {
                var author = authors[i];
                _db.Authors.Add(new AuthorEntity
                {
                    ApplicationId = applicationId,
                    VersionNo = nextAuthorVer,
                    IsCurrent = true,
                    SequenceNo = i + 1,
                    FullName = author.FullName.Trim(),
                    Affiliation = string.IsNullOrWhiteSpace(author.Affiliation) ? null : author.Affiliation.Trim(),
                    IsNhls = author.IsNhls,
                    IsCorresponding = author.IsCorresponding || (i == 0 && !authors.Any(x => x.IsCorresponding)),
                    Contribution = string.IsNullOrWhiteSpace(author.Contribution) ? null : author.Contribution.Trim(),
                    Email = string.IsNullOrWhiteSpace(author.Email) ? null : author.Email.Trim()
                });
            }
        }

        private async Task SaveSectionCAsync(int applicationId, int userId, ApplicantProfileViewModel model, DateTime nowUtc, CancellationToken ct)
        {
            int nextVer = await NextVersionAsync(_db.ApplicationJournals.Where(x => x.ApplicationId == applicationId), x => x.VersionNo, x => x.IsCurrent = false, ct);
            var parts = (model.IssnOrEissn ?? string.Empty).Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            _db.ApplicationJournals.Add(new ApplicationJournalEntity
            {
                ApplicationId = applicationId,
                VersionNo = nextVer,
                IsCurrent = true,
                JournalName = model.JournalName.Trim(),
                PublisherName = model.PublisherName.Trim(),
                Issn = parts.Length > 0 ? parts[0] : null,
                Eissn = parts.Length > 1 ? parts[1] : null,
                WebsiteUrl = model.JournalWebsite,
                OpenAccessModelValueId = model.OpenAccessModelValueId,
                IndexingClaims = model.IndexingClaimsJoined,
                WaiverRequested = model.WaiverRequestedBool,
                WaiverDetails = model.WaiverDiscountDetails,
                ScreeningOutcome = string.IsNullOrWhiteSpace(model.JournalScreeningOutcome) ? "Pending" : model.JournalScreeningOutcome.Trim(),
                SavedAt = nowUtc,
                SavedByUserId = userId
            });
        }

        private async Task SaveSectionDAndDeclarationsAsync(int applicationId, int userId, ApplicantProfileViewModel model, DateTime nowUtc, CancellationToken ct)
        {
            string currency = string.IsNullOrWhiteSpace(model.NormalizedCurrencyCode) ? "ZAR" : model.NormalizedCurrencyCode;
            int costCentreId = await _db.Database.SqlQueryRaw<int>(@"SELECT TOP (1) [CostCentreId] AS [Value] FROM [apc].[CostCentre] WHERE [IsActive] = 1 ORDER BY CASE WHEN [CostCentreId] = {0} THEN 0 ELSE 1 END, [CostCentreId]", model.CostCentreId ?? 0).FirstAsync(ct);
            int nextVer = await NextVersionAsync(_db.ApplicationFees.Where(x => x.ApplicationId == applicationId), x => x.VersionNo, x => x.IsCurrent = false, ct);

            _db.ApplicationFees.Add(new ApplicationFeeEntity
            {
                ApplicationId = applicationId,
                VersionNo = nextVer,
                IsCurrent = true,
                InvoiceNumber = model.InvoiceQuotationNumber,
                InvoiceDate = model.InvoiceQuotationDate,
                ApcAmount = model.ApcAmount,
                CurrencyCode = currency,
                VatIncluded = model.VatIncludedBool,
                VatAmount = model.VatTaxAmount,
                DiscountWaiverAmount = model.DiscountWaiverAmount ?? 0m,
                ConfirmedCofundingAmount = model.OtherConfirmedFundingAmount ?? 0m,
                AmountRequested = model.AmountRequestedFromNhls,
                ExchangeRate = model.ExchangeRate,
                ExchangeRateSource = model.ExchangeRateSource,
                ExchangeRateDate = model.ExchangeRateDate,
                ZarEquivalent = model.ZarEquivalent,
                CostCentreId = costCentreId,
                SavedAt = nowUtc,
                SavedByUserId = userId
            });
        }
        private async Task SaveSectionDAsync(
    int applicationId,
    int userId,
    ApplicantProfileViewModel model,
    DateTime nowUtc,
    CancellationToken ct)
        {
            string currency = string.IsNullOrWhiteSpace(model.NormalizedCurrencyCode) ? "ZAR" : model.NormalizedCurrencyCode;
            int costCentreId = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) [CostCentreId] AS [Value]
              FROM [apc].[CostCentre]
              WHERE [IsActive] = 1
              ORDER BY CASE WHEN [CostCentreId] = {0} THEN 0 ELSE 1 END, [CostCentreId]",
                    model.CostCentreId ?? 0)
                .FirstAsync(ct);

            int nextVer = await NextVersionAsync(
                _db.ApplicationFees.Where(x => x.ApplicationId == applicationId),
                x => x.VersionNo,
                x => x.IsCurrent = false,
                ct);

            _db.ApplicationFees.Add(new ApplicationFeeEntity
            {
                ApplicationId = applicationId,
                VersionNo = nextVer,
                IsCurrent = true,
                InvoiceNumber = model.InvoiceQuotationNumber,
                InvoiceDate = model.InvoiceQuotationDate,
                ApcAmount = model.ApcAmount,
                CurrencyCode = currency,
                VatIncluded = model.VatIncludedBool,
                VatAmount = model.VatTaxAmount,
                DiscountWaiverAmount = model.DiscountWaiverAmount ?? 0m,
                ConfirmedCofundingAmount = model.OtherConfirmedFundingAmount ?? 0m,
                AmountRequested = model.AmountRequestedFromNhls,
                ExchangeRate = model.ExchangeRate,
                ExchangeRateSource = model.ExchangeRateSource,
                ExchangeRateDate = model.ExchangeRateDate,
                ZarEquivalent = model.ZarEquivalent,
                CostCentreId = costCentreId,
                SavedAt = nowUtc,
                SavedByUserId = userId
            });
        }

        private async Task SaveDeclarationAsync(
            int applicationId,
            int userId,
            ApplicantProfileViewModel model,
            DateTime nowUtc,
            CancellationToken ct)
        {
            bool hasAnyDeclarationInput =
                model.AccuracyDeclaration ||
                model.OtherFundingDeclaration ||
                model.NoDuplicateClaimDeclaration ||
                model.PublicationEthicsDeclaration ||
                model.PopiaConsentDeclaration ||
                model.HasConflictOfInterest ||
                !string.IsNullOrWhiteSpace(model.ConflictOfInterestDetails) ||
                !string.IsNullOrWhiteSpace(model.ElectronicSignatureName) ||
                model.ElectronicSignatureDate.HasValue ||
                model.ElectronicSignatureAffirmation;

            if (!hasAnyDeclarationInput)
                return;

            int privacyNoticeId = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT TOP (1) [PrivacyNoticeId] AS [Value]
              FROM [apc].[PrivacyNotice]
              ORDER BY [PrivacyNoticeId] DESC")
                .FirstOrDefaultAsync(ct);

            if (privacyNoticeId <= 0)
                return;

            int nextVer = await _db.Database
                .SqlQueryRaw<int>(
                    @"SELECT COALESCE(MAX([VersionNo]), 0) + 1 AS [Value]
              FROM [apc].[Declaration]
              WHERE [ApplicationId] = {0}",
                    applicationId)
                .FirstAsync(ct);

            await _db.Database.ExecuteSqlRawAsync(
                @"UPDATE [apc].[Declaration]
          SET [IsCurrent] = 0
          WHERE [ApplicationId] = {0} AND [IsCurrent] = 1",
                [applicationId],
                ct);

            DateTime signedAtUtc = model.ElectronicSignatureDate.HasValue
                ? model.ElectronicSignatureDate.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                : nowUtc;

            string signatureName = string.IsNullOrWhiteSpace(model.ElectronicSignatureName)
                ? (model.FullName ?? string.Empty).Trim()
                : model.ElectronicSignatureName.Trim();

            string? ipAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString();

            await _db.Database.ExecuteSqlRawAsync(
                @"INSERT INTO [apc].[Declaration]
            ([ApplicationId], [VersionNo], [IsCurrent], [PrivacyNoticeId],
             [AccuracyDeclared], [OtherFundingDeclared], [NoDuplicateDeclared],
             [PublicationEthicsDeclared], [PopiaAcknowledged], [HasConflictOfInterest],
             [ConflictDetails], [SignatureName], [SignedAt], [IpAddress])
          VALUES
            ({0}, {1}, 1, {2},
             {3}, {4}, {5},
             {6}, {7}, {8},
             {9}, {10}, {11}, {12})",
                [
                    applicationId,
            nextVer,
            privacyNoticeId,
            model.AccuracyDeclaration,
            model.OtherFundingDeclaration,
            model.NoDuplicateClaimDeclaration,
            model.PublicationEthicsDeclaration,
            model.PopiaConsentDeclaration,
            model.HasConflictOfInterest,
            string.IsNullOrWhiteSpace(model.ConflictOfInterestDetails) ? null : model.ConflictOfInterestDetails.Trim(),
            signatureName,
            signedAtUtc,
            ipAddress
                ],
                ct);
        }

        private static async Task<int> NextVersionAsync<TEntity>(IQueryable<TEntity> query, Func<TEntity, int> versionSelector, Action<TEntity> markInactive, CancellationToken ct) where TEntity : class
        {
            var existing = await query.ToListAsync(ct);
            if (existing.Count == 0) return 1;
            foreach (var row in existing) markInactive(row);
            return existing.Max(versionSelector) + 1;
        }

        private string? GetSessionValue(string key)
        {
            try
            {
                var session = HttpContext?.Features.Get<ISessionFeature>()?.Session;
                return session != null && session.IsAvailable ? session.GetString(key) : null;
            }
            catch { return null; }
        }
        private async Task PopulateKnownUserDetailsAsync(
            ApplicantProfileViewModel model,
            string? employeeNumber,
            CancellationToken ct)
        {
            var verified = DeserializeVerifiedEmployee();
            var empNo = employeeNumber?.Trim()
                ?? GetSessionValue("VerifiedEmployeeNumber")
                ?? GetSessionValue("EmployeeNumber")
                ?? User.FindFirst("EmployeeNumber")?.Value
                ?? verified?.HrNumber
                ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(empNo) && string.IsNullOrWhiteSpace(model.EmployeeNumber))
                model.EmployeeNumber = empNo;

            PortalUserViewModel? portalUser = !string.IsNullOrWhiteSpace(model.EmployeeNumber)
                ? await _portalUsers.GetUserViewAsync(model.EmployeeNumber, ct)
                : null;

            if (portalUser is not null)
                ViewBag.PortalUser = portalUser;

            if (string.IsNullOrWhiteSpace(model.FullName))
                model.FullName = User.FindFirst("FullName")?.Value
                    ?? GetSessionValue("FullName")
                    ?? portalUser?.FullName
                    ?? string.Empty;

            if (string.IsNullOrWhiteSpace(model.NhlsEmail))
                model.NhlsEmail = GetSessionValue("NhlsEmail")
                    ?? GetSessionValue("Email")
                    ?? verified?.Profile?.Email
                    ?? portalUser?.Email
                    ?? string.Empty;

            // Address
            if (string.IsNullOrWhiteSpace(model.Address))
                model.Address = GetSessionValue("EmployeeAddress")
                    ?? verified?.Profile?.Address
                    ?? portalUser?.Address
                    ?? string.Empty;

            // Department / Discipline (prefer applicant's own Department/DepartmentRid first)
            var deptText = GetSessionValue("Department")
                ?? verified?.Profile?.Department
                ?? portalUser?.Department;
            var deptRidStr = GetSessionValue("DepartmentRid")
                ?? verified?.Profile?.DepartmentRid?.ToString();

            if (string.IsNullOrWhiteSpace(model.Department))
                model.Department = deptText;

            if (string.IsNullOrWhiteSpace(model.DepartmentId))
            {
                var matchedDept = MatchSelectValue(model.Departments, deptRidStr, deptText);
                model.DepartmentId = !string.IsNullOrWhiteSpace(matchedDept)
                    ? matchedDept
                    : (deptRidStr ?? string.Empty);
            }
            // Position / Designation
            var positionText = GetSessionValue("PositionDesignation")
                ?? verified?.Profile?.Occupation
                ?? portalUser?.Occupation;
            var occupationRidStr = GetSessionValue("OccupationRid")
                ?? verified?.Profile?.OccupationRid?.ToString();

            if (string.IsNullOrWhiteSpace(model.PositionDesignation))
                model.PositionDesignation = positionText ?? string.Empty;

            if (string.IsNullOrWhiteSpace(model.Occupation))
                model.Occupation = positionText;

            if (model.PositionId is null && int.TryParse(occupationRidStr, out var occRid) && occRid > 0)
                model.PositionId = occRid;

            // Business Unit (infer from session or verified Department text)
            if (string.IsNullOrWhiteSpace(model.BusinessUnitId))
            {
                var buCandidate = GetSessionValue("BusinessUnitId")
                    ?? GetSessionValue("BusinessUnit")
                    ?? InferBusinessUnitFromDepartment(deptText);

                if (!string.IsNullOrWhiteSpace(buCandidate))
                    model.BusinessUnitId = MatchSelectValue(model.BusinessUnits, buCandidate, buCandidate) ?? buCandidate;
            }

            // Province / Site
            var siteCandidate = GetSessionValue("ProvinceSiteId") ?? GetSessionValue("SiteId") ?? GetSessionValue("Province");
            if (string.IsNullOrWhiteSpace(model.ProvinceSiteId) && !string.IsNullOrWhiteSpace(siteCandidate))
                model.ProvinceSiteId = MatchSelectValue(model.ProvinceSites, siteCandidate, siteCandidate) ?? siteCandidate;

            // Manager / HOD details
            model.ManagerFullName ??= GetSessionValue("ManagerFullName") ?? portalUser?.ManagerFullName;
            model.ManagerEmail ??= GetSessionValue("ManagerEmail") ?? portalUser?.ManagerEmail;
            model.ManagerHrNumber ??= GetSessionValue("ManagerHrNumber") ?? portalUser?.ManagerHrNumber;
            model.ManagerJobTitle ??= GetSessionValue("ManagerJobTitle") ?? portalUser?.ManagerJobTitle;
            model.ManagerOccupationRid ??= portalUser?.ManagerOccupationRid
                ?? (int.TryParse(GetSessionValue("ManagerOccupationRid"), out var mOcc) ? mOcc : null);
            model.ManagerDepartmentRid ??= portalUser?.ManagerDepartmentRid
                ?? (int.TryParse(GetSessionValue("ManagerDepartmentRid"), out var mDept) ? mDept : null);
            model.ManagerEmployeeRid ??= portalUser?.ManagerEmployeeRid
                ?? (int.TryParse(GetSessionValue("ManagerEmployeeRid"), out var mEmp) ? mEmp : null);

            if (string.IsNullOrWhiteSpace(model.ManagerHodId))
                model.ManagerHodId = GetSessionValue("ManagerHodId")
                    ?? model.ManagerEmployeeRid?.ToString()
                    ?? model.ManagerHrNumber
                    ?? string.Empty;

            if (string.IsNullOrWhiteSpace(model.ManagerHodDisplay))
            {
                var display = GetSessionValue("ManagerHodDisplay");
                if (string.IsNullOrWhiteSpace(display))
                {
                    var parts = new[] { model.ManagerFullName, model.ManagerJobTitle, model.ManagerEmail }
                        .Where(s => !string.IsNullOrWhiteSpace(s));
                    display = string.Join(" · ", parts);
                }
                model.ManagerHodDisplay = display;
            }
        }

        private static string? InferBusinessUnitFromDepartment(string? deptText)
        {
            if (string.IsNullOrWhiteSpace(deptText)) return null;
            if (deptText.Contains("NICD", StringComparison.OrdinalIgnoreCase)) return "NICD";
            if (deptText.Contains("Academic", StringComparison.OrdinalIgnoreCase)) return "Academic Affairs & Research";
            return null;
        }

        private static string? MatchSelectValue(
            IEnumerable<SelectListItem>? items,
            string? idCandidate,
            string? textCandidate)
        {
            if (items is null) return null;
            var list = items.ToList();
            if (list.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(idCandidate))
            {
                var byValue = list.FirstOrDefault(i =>
                    string.Equals(i.Value?.Trim(), idCandidate.Trim(), StringComparison.OrdinalIgnoreCase));
                if (byValue is not null) return byValue.Value;
            }

            if (!string.IsNullOrWhiteSpace(textCandidate))
            {
                var byText = list.FirstOrDefault(i =>
                    string.Equals(i.Text?.Trim(), textCandidate.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    (i.Text?.Contains(textCandidate.Trim(), StringComparison.OrdinalIgnoreCase) ?? false));
                if (byText is not null) return byText.Value;
            }

            return null;
        }

        private VerifiedEmployeeSessionData? DeserializeVerifiedEmployee()
        {
            var rawJson = GetSessionValue("VerifiedEmployeeJson");
            if (string.IsNullOrWhiteSpace(rawJson)) return null;
            try
            {
                var payload = JsonSerializer.Deserialize<VerifiedEmployeePayload>(rawJson, _jsonOptions);
                return payload?.Session ?? JsonSerializer.Deserialize<VerifiedEmployeeSessionData>(rawJson, _jsonOptions);
            }
            catch { return null; }
        }

        private async Task PopulateReferenceListsAsync(ApplicantProfileViewModel model, CancellationToken ct)
        {
            var dbSites = await _db.Database
      .SqlQueryRaw<SiteRow>(
          @"SELECT [SiteId],
                 COALESCE([Code], '') AS [Code],
                 COALESCE(NULLIF(LTRIM(RTRIM([Name])), ''), CAST([SiteId] AS NVARCHAR(50))) AS [Name],
                 COALESCE([Province], '') AS [Province]
          FROM [apc].[Site]
          WHERE [IsActive] = 1
          ORDER BY [Province], [Name], [SiteId]")
      .ToListAsync(ct);

            var sites = dbSites
                .Select(s =>
                {
                    var label = string.IsNullOrWhiteSpace(s.Code) ? s.Name : $"{s.Code} - {s.Name}";
                    if (!string.IsNullOrWhiteSpace(s.Province))
                        label += $" ({s.Province})";

                    return new SelectListItem
                    {
                        Value = s.SiteId.ToString(),
                        Text = label
                    };
                })
                .ToList();

            model.ProvinceSites = sites.Count > 0 ? sites : DefaultProvinces;
            var dbBusinessUnits = await _db.Database
                  .SqlQueryRaw<BusinessUnitRow>(
                      @"SELECT [BusinessUnitId],
                             COALESCE([Code], '') AS [Code],
                             COALESCE(NULLIF(LTRIM(RTRIM([Name])), ''), CAST([BusinessUnitId] AS NVARCHAR(50))) AS [Name]
                      FROM [apc].[BusinessUnit]
                      WHERE [IsActive] = 1
                      ORDER BY [Name], [BusinessUnitId]")
                  .ToListAsync(ct);

            var businessUnits = dbBusinessUnits
                .Select(bu => new SelectListItem
                {
                    Value = bu.BusinessUnitId.ToString(),
                    Text = string.IsNullOrWhiteSpace(bu.Code) ? bu.Name : $"{bu.Code} - {bu.Name}"
                })
                .ToList();

            model.BusinessUnits = businessUnits.Count > 0 ? businessUnits : DefaultBusinessUnits;
            model.BusinessUnits = businessUnits.Count > 0 ? businessUnits : DefaultBusinessUnits;
            model.PublicationTypes = await _lookups.GetOptionsAsync("PublicationType", ct);
            model.ManuscriptStatuses = await _lookups.GetOptionsAsync("ManuscriptStatus", ct);
            model.Departments = await _lookups.GetOptionsAsync("Department", ct);
            model.Positions = await _lookups.GetOptionsAsync("Position", ct);
            model.AuthorPositions = await _lookups.GetOptionsAsync("AuthorPosition", ct);
            model.OpenAccessModels = await _lookups.GetOptionsAsync("OpenAccessModel", ct);
            model.IndexingClaimOptions = await _lookups.GetOptionsAsync("IndexingClaim", ct);
            model.ScreeningOutcomes = await _lookups.GetOptionsAsync("ScreeningOutcome", ct);
            model.Currencies = await _lookups.GetOptionsAsync("Currency", ct);
            var dbCostCentres = await _db.Database
            .SqlQueryRaw<CostCentreRow>(
                @"SELECT [CostCentreId],
                 COALESCE([Code], '') AS [Code],
                 COALESCE(NULLIF(LTRIM(RTRIM([Name])), ''), CAST([CostCentreId] AS NVARCHAR(50))) AS [Name],
                 COALESCE([FundCode], '') AS [FundCode]
          FROM [apc].[CostCentre]
          WHERE [IsActive] = 1
          ORDER BY [Code], [Name], [CostCentreId]")
            .ToListAsync(ct);

            model.CostCentres = dbCostCentres
                .Select(cc =>
                {
                    var label = string.IsNullOrWhiteSpace(cc.Code) ? cc.Name : $"{cc.Code} - {cc.Name}";
                    if (!string.IsNullOrWhiteSpace(cc.FundCode))
                        label += $" ({cc.FundCode})";

                    return new SelectListItem
                    {
                        Value = cc.CostCentreId.ToString(),
                        Text = label
                    };
                })
                .ToList();
        }

        public IActionResult Privacy() => View();

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}