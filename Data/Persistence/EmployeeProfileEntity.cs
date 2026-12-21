using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace Data.Persistence
{
    public class ApplicationHeaderEntity
    {
        public int ApplicationId { get; set; }
        public int FundingCallId { get; set; }
        public int StatusId { get; set; }
        public int CreatedByUserId { get; set; }
        public DateTime LastSavedAt { get; set; }
        public int ModifiedByUserId { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public string Status { get; set; } = "Draft";
        public int ApplicantUserId { get; set; }
        public bool AccuracyDeclaration { get; set; }
        public bool OtherFundingDeclaration { get; set; }
        public bool NoDuplicateClaimDeclaration { get; set; }
        public bool PublicationEthicsDeclaration { get; set; }
        public bool PopiaConsentDeclaration { get; set; }
        public string? ConflictOfInterest { get; set; }
        public string? ConflictOfInterestDetails { get; set; }
        public string? ElectronicSignatureName { get; set; }
        public DateOnly? ElectronicSignatureDate { get; set; }
        public bool ElectronicSignatureAffirmation { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

    }

    public class EmployeeProfileEntity
    {
        public int EmployeeProfileId { get; set; }
        public int UserId { get; set; }
        public int? BusinessUnitId { get; set; }
        public int? DepartmentId { get; set; }
        public int? SiteId { get; set; }
        public int? PositionId { get; set; }
        public int? ManagerUserId { get; set; }
        public string? Orcid { get; set; }
        public string EmploymentCategory { get; set; } = "Permanent";
        public string? OtherInstitutionName { get; set; }
        public string? OtherInstitutionFundingOutcome { get; set; }
        public string ProfileSource { get; set; } = "HR";
        public DateTime? HrSyncedAt { get; set; }
        public string? DiscrepancyNote { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class ApplicationApplicantEntity
    {
        public int ApplicationApplicantId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public string EmployeeNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public int? BusinessUnitId { get; set; }
        public int? DepartmentId { get; set; }
        public int? SiteId { get; set; }
        public int? PositionId { get; set; }
        public int? ManagerUserId { get; set; }
        public string? Orcid { get; set; }
        public string EmploymentCategory { get; set; } = "Permanent";
        public string? OtherInstitutionName { get; set; }
        public string? OtherInstitutionFundingOutcome { get; set; }
        public string? DiscrepancyReported { get; set; }
        public DateTime SavedAt { get; set; }
        public int SavedByUserId { get; set; }
    }

    public class ApplicationArticleEntity
    {
        public int ApplicationArticleId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public string ManuscriptTitle { get; set; } = string.Empty;
        public string ManuscriptTitleKey { get; set; } = string.Empty;
        public int? PublicationTypeValueId { get; set; }
        public string? AbstractText { get; set; }
        public string? ManuscriptDoi { get; set; }
        public int? ManuscriptStatusValueId { get; set; }
        public DateOnly? AcceptanceDate { get; set; }
        public string? ApplicantAuthorPosition { get; set; }
        public string? NhlsAffiliationWording { get; set; }
        public string? ResearchEthicsReference { get; set; }
        public DateTime SavedAt { get; set; }
        public int SavedByUserId { get; set; }
    }

    public class AuthorEntity
    {
        public int AuthorId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public int SequenceNo { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? Affiliation { get; set; }
        public bool IsNhls { get; set; }
        public bool IsCorresponding { get; set; }
        public string? Contribution { get; set; }
        public string? Email { get; set; }
    }

    public class ApplicationJournalEntity
    {
        public int ApplicationJournalId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public string JournalName { get; set; } = string.Empty;
        public string PublisherName { get; set; } = string.Empty;
        public string? Issn { get; set; }
        public string? Eissn { get; set; }
        public string? WebsiteUrl { get; set; }
        public int? OpenAccessModelValueId { get; set; }
        public string? IndexingClaims { get; set; }
        public bool WaiverRequested { get; set; }
        public string? WaiverDetails { get; set; }
        public string ScreeningOutcome { get; set; } = "Pending";
        public bool? IsDhetAccredited { get; set; }
        public string? ScreeningEvidence { get; set; }
        public int? ScreenedByUserId { get; set; }
        public DateTime? ScreenedAt { get; set; }
        public DateTime SavedAt { get; set; }
        public int SavedByUserId { get; set; }
    }

    public class ApplicationFeeEntity
    {
        public int ApplicationFeeId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public string? InvoiceNumber { get; set; }
        public DateOnly? InvoiceDate { get; set; }
        public decimal? ApcAmount { get; set; }
        public string? CurrencyCode { get; set; }
        public bool? VatIncluded { get; set; }
        public decimal? VatAmount { get; set; }
        public decimal DiscountWaiverAmount { get; set; }
        public decimal ConfirmedCofundingAmount { get; set; }
        public decimal? AmountRequested { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? ExchangeRateSource { get; set; }
        public DateOnly? ExchangeRateDate { get; set; }
        public decimal? ZarEquivalent { get; set; }
        public int? CostCentreId { get; set; }
        public DateTime SavedAt { get; set; }
        public int SavedByUserId { get; set; }
    }

    public class CofundingSourceEntity
    {
        public int CofundingSourceId { get; set; }
        public int ApplicationId { get; set; }
        public int VersionNo { get; set; }
        public bool IsCurrent { get; set; }
        public string SourceType { get; set; } = "External";
        public string SourceName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string CurrencyCode { get; set; } = "ZAR";
        public bool IsConfirmed { get; set; }
    }

    public class ConflictDeclarationEntity
    {
        public int ConflictDeclarationId { get; set; }
        public int ReviewAssignmentId { get; set; }
        public bool HasConflict { get; set; }
        public string? Details { get; set; }
        public DateTime DeclaredAt { get; set; }
    }

    public class AttachmentEntity
    {
        public int AttachmentId { get; set; }
        public int ApplicationId { get; set; }
        public int DocumentTypeId { get; set; }
        public int CurrentVersionNo { get; set; }
        public bool IsDeleted { get; set; }
        public ICollection<AttachmentVersionEntity> Versions { get; set; } = new List<AttachmentVersionEntity>();
    }

    public class AttachmentVersionEntity
    {
        public int AttachmentVersionId { get; set; }
        public int AttachmentId { get; set; }
        public int VersionNo { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = "application/octet-stream";
        public long SizeBytes { get; set; }
        public string StoragePath { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public string ScanStatus { get; set; } = "Pending";
        public string? ScanDetail { get; set; }
        public int UploadedByUserId { get; set; }
        public DateTime UploadedAt { get; set; }
        public AttachmentEntity? Attachment { get; set; }
    }
}