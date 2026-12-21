using Service.Workflow;
using System;
using System.Collections.Generic;

namespace Service.Messaging
{
    public class InboxPageViewModel
    {
        public int CurrentUserId { get; set; }
        public string CurrentRoleCode { get; set; } = ApcRoleCodes.Applicant;
        public int UnreadCount { get; set; }
        public int? SelectedApplicationId { get; set; }
        public string? SearchQuery { get; set; }
        public string Filter { get; set; } = "all";
        public List<InboxThreadSummaryViewModel> Threads { get; set; } = new();
        public List<InboxMessageItemViewModel> ActiveMessages { get; set; } = new();
        public FullApplicantDossierViewModel? SelectedDossier { get; set; }
    }

    public class InboxThreadSummaryViewModel
    {
        public int ApplicationId { get; set; }
        public string CaseNumber { get; set; } = string.Empty;
        public string ApplicantName { get; set; } = string.Empty;
        public string ApplicantEmployeeNumber { get; set; } = string.Empty;
        public string ManuscriptTitle { get; set; } = string.Empty;
        public string StatusCode { get; set; } = "Draft";
        public string ApplicationStatus { get; set; } = "Draft";
        public string LastSenderName { get; set; } = string.Empty;
        public string LastMessagePreview { get; set; } = string.Empty;
        public DateTime LastMessageAt { get; set; }
        public int UnreadCount { get; set; }
        public int TotalMessages { get; set; }
    }

    public class InboxMessageItemViewModel
    {
        public int CaseMessageId { get; set; }
        public int ApplicationId { get; set; }
        public int AuthorUserId { get; set; }
        public string AuthorName { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public bool IsConfidential { get; set; }
        public bool IsMine { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class DossierAttachmentItem
    {
        public int DocumentTypeId { get; set; }
        public int VersionId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public DateTime? UploadedAt { get; set; }
    }

    public sealed class DossierHistoryItem
    {
        public string? FromStatusCode { get; set; }
        public string ToStatusCode { get; set; } = string.Empty;
        public string ActionCode { get; set; } = string.Empty;
        public string ActorRoleCode { get; set; } = string.Empty;
        public string ActorName { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class FullApplicantDossierViewModel
    {
        public int ApplicationId { get; set; }
        public string CaseNumber { get; set; } = string.Empty;
        public string StatusCode { get; set; } = string.Empty;

        // Section A: Applicant Profile
        public string FullName { get; set; } = string.Empty;
        public string EmployeeNumber { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Orcid { get; set; } = string.Empty;
        public string EmploymentCategory { get; set; } = string.Empty;
        public string BusinessUnitId { get; set; } = string.Empty;
        public string DepartmentId { get; set; } = string.Empty;
        public string SiteId { get; set; } = string.Empty;
        public string? OtherInstitutionName { get; set; }
        public string? OtherInstitutionFundingOutcome { get; set; }
        public string? DiscrepancyReported { get; set; }

        // Section B: Article & Authors
        public string ManuscriptTitle { get; set; } = string.Empty;
        public string ManuscriptDoi { get; set; } = string.Empty;
        public DateOnly? AcceptanceDate { get; set; }
        public string ApplicantAuthorPosition { get; set; } = string.Empty;
        public string NhlsAffiliationWording { get; set; } = string.Empty;
        public string ResearchEthicsReference { get; set; } = string.Empty;
        public string AbstractText { get; set; } = string.Empty;
        public List<string> Authors { get; set; } = new();

        // Section C: Journal & Screening
        public string JournalName { get; set; } = string.Empty;
        public string PublisherName { get; set; } = string.Empty;
        public string Issn { get; set; } = string.Empty;
        public string JournalWebsite { get; set; } = string.Empty;
        public string IndexingClaims { get; set; } = string.Empty;
        public string ScreeningOutcome { get; set; } = string.Empty;
        public string WaiverRequested { get; set; } = string.Empty;

        // Section D: Financials
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateOnly? InvoiceDate { get; set; }
        public string CurrencyCode { get; set; } = "ZAR";
        public decimal ApcAmount { get; set; }
        public decimal DiscountWaiverAmount { get; set; }
        public decimal ConfirmedCofundingAmount { get; set; }
        public decimal AmountRequested { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal? ZarEquivalent { get; set; }

        // Section F: Evidence Files
        public List<DossierAttachmentItem> Attachments { get; set; } = new();

        // Audit Trail & Role-Based Next Actions
        public List<DossierHistoryItem> StatusHistory { get; set; } = new();
        public List<WorkflowTransitionRule> AvailableTransitions { get; set; } = new();
    }
}