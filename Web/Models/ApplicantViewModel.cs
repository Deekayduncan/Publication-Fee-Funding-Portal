using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Service.Attachments;

namespace Web.Models
{
    public sealed class AuthorInputModel
    {
        [Required(ErrorMessage = "Author full name is required.")]
        [StringLength(200)]
        public string FullName { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Affiliation { get; set; }

        public bool IsNhls { get; set; }

        public bool IsCorresponding { get; set; }

        [StringLength(500)]
        public string? Contribution { get; set; }

        [EmailAddress(ErrorMessage = "Please enter a valid author email address.")]
        [StringLength(256)]
        public string? Email { get; set; }
    }

    public class ApplicantProfileViewModel : IValidatableObject
    {
        public int? ApplicationId { get; set; }
        public int? SavedByUserId { get; set; }

        // ==========================================
        // SECTION A: APPLICANT PROFILE
        // ([apc].[EmployeeProfile] & [apc].[ApplicationApplicant])
        // ==========================================

        [Required(ErrorMessage = "Employee/personnel number is required.")]
        [StringLength(30)]
        [Display(Name = "Employee / Personnel Number")]
        public string EmployeeNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(200)]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [StringLength(100)]
        public string? FirstName { get; set; }

        [StringLength(100)]
        public string? Surname { get; set; }

        [StringLength(300)]
        [Display(Name = "Manager / HOD Details")]
        public string? ManagerHodDisplay { get; set; } = string.Empty;

        [StringLength(200)]
        [Display(Name = "Manager Full Name")]
        public string? ManagerFullName { get; set; }

        [StringLength(256)]
        [Display(Name = "Manager Email")]
        public string? ManagerEmail { get; set; }

        [StringLength(30)]
        [Display(Name = "Manager HR Number")]
        public string? ManagerHrNumber { get; set; }

        [Display(Name = "Manager Occupation RID")]
        public int? ManagerOccupationRid { get; set; }

        [Display(Name = "Manager Department RID")]
        public int? ManagerDepartmentRid { get; set; }

        [StringLength(200)]
        [Display(Name = "Manager Job Title")]
        public string? ManagerJobTitle { get; set; }

        [Display(Name = "Manager Employee RID")]
        public int? ManagerEmployeeRid { get; set; }

        [Required(ErrorMessage = "NHLS email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid NHLS email address.")]
        [StringLength(256)]
        [Display(Name = "NHLS Email")]
        public string NhlsEmail { get; set; } = string.Empty;

        public int? EmployeeRid { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Date of Birth")]
        public DateOnly? DateOfBirth { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Employment Date")]
        public DateOnly? EmploymentDate { get; set; }

        [StringLength(50)]
        [Display(Name = "ID Number")]
        public string? IdNumber { get; set; }

        [StringLength(500)]
        [Display(Name = "Residential Address")]
        public string? Address { get; set; }

        [StringLength(50)]
        [Display(Name = "Cellphone Number")]
        public string? Cell { get; set; }

        [StringLength(50)]
        [Display(Name = "Telephone Number")]
        public string? Telephone { get; set; }

        // Business Unit -> [BusinessUnitId] int NULL
        [Required(ErrorMessage = "Please select a business unit, institute, or academic division.")]
        [Display(Name = "Business Unit / Institute / Academic Division")]
        public string BusinessUnitId { get; set; } = string.Empty;

        public int? BusinessUnitFkId =>
            int.TryParse(BusinessUnitId, out var id) ? id : null;

        public IEnumerable<SelectListItem> BusinessUnits { get; set; }
            = new List<SelectListItem>();

        // Department -> [DepartmentId] int NULL
        [Required(ErrorMessage = "Please select a department or discipline.")]
        [Display(Name = "Department / Discipline")]
        public string DepartmentId { get; set; } = string.Empty;

        public int? DepartmentFkId =>
            int.TryParse(DepartmentId, out var id) ? id : null;

        public string? Department { get; set; }
        public int? DepartmentRid { get; set; }

        public IEnumerable<SelectListItem> Departments { get; set; }
            = new List<SelectListItem>();

        // Province / Site -> [SiteId] int NULL
        [Required(ErrorMessage = "Please select a province or site.")]
        [Display(Name = "Province / Site")]
        public string ProvinceSiteId { get; set; } = string.Empty;

        public int? SiteId =>
            int.TryParse(ProvinceSiteId, out var id) ? id : null;

        public IEnumerable<SelectListItem> ProvinceSites { get; set; }
            = new List<SelectListItem>();

        // Position -> [PositionId] int NULL + designation text
        [Required(ErrorMessage = "Please specify your position or designation.")]
        [StringLength(200)]
        [Display(Name = "Position / Designation")]
        public string PositionDesignation { get; set; } = string.Empty;

        public int? PositionId { get; set; }
        public string? Occupation { get; set; }

        public IEnumerable<SelectListItem> Positions { get; set; }
            = new List<SelectListItem>();

        // Manager / HOD -> [ManagerUserId] int NULL
        [StringLength(50)]
        [Display(Name = "Manager / HOD ID")]
        public string? ManagerHodId { get; set; } = string.Empty;

        public int? ManagerUserId =>
            int.TryParse(ManagerHodId, out var id) ? id : null;

        // Complete NHLS reporting hierarchy
        public List<VerifiedReportingLevel> ReportingHierarchy { get; set; }
            = new List<VerifiedReportingLevel>();

        [StringLength(19)]
        [RegularExpression(
            @"^(\d{4}-\d{4}-\d{4}-\d{3}[\dX])?$",
            ErrorMessage = "ORCID must follow the format 0000-0000-0000-0000.")]
        [Display(Name = "ORCID iD")]
        public string? Orcid { get; set; }

        // Required by [EmployeeProfile] & [ApplicationApplicant]
        [Required(ErrorMessage = "Employment category is required.")]
        [StringLength(40)]
        [Display(Name = "Employment Category")]
        public string EmploymentCategory { get; set; } = "Permanent";

        [StringLength(200)]
        [Display(Name = "Other Institution Name")]
        public string? OtherInstitutionName { get; set; }

        [StringLength(40)]
        [Display(Name = "Other Institution Funding Outcome")]
        public string? OtherInstitutionFundingOutcome { get; set; }

        [StringLength(1000)]
        [Display(Name = "Discrepancy / Profile Note")]
        public string? DiscrepancyNote { get; set; }

        [StringLength(20)]
        public string ProfileSource { get; set; } = "HR";

        // ==========================================
        // SECTION B: ARTICLE AND AUTHORSHIP
        // ([apc].[ApplicationArticle] & [apc].[Author])
        // ==========================================

        [Required(ErrorMessage = "Manuscript title is required.")]
        [StringLength(500)]
        [Display(Name = "Manuscript Title")]
        public string ManuscriptTitle { get; set; } = string.Empty;

        [Required(ErrorMessage = "Publication type is required.")]
        [Display(Name = "Publication Type")]
        public string PublicationType { get; set; } = string.Empty;

        public int? PublicationTypeValueId =>
            int.TryParse(PublicationType, out var id) ? id : null;

        public IEnumerable<SelectListItem> PublicationTypes { get; set; }
            = new List<SelectListItem>();

        [Required(ErrorMessage = "Abstract / summary is required.")]
        [Display(Name = "Abstract / Summary")]
        public string AbstractSummary { get; set; } = string.Empty;

        [StringLength(200)]
        [Display(Name = "Manuscript Reference / DOI")]
        public string ManuscriptReferenceDoi { get; set; } = string.Empty;

        [Required(ErrorMessage = "Application / manuscript status is required.")]
        [Display(Name = "Application / Manuscript Status")]
        public string ManuscriptStatus { get; set; } = string.Empty;

        public int? ManuscriptStatusValueId =>
            int.TryParse(ManuscriptStatus, out var id) ? id : null;

        public IEnumerable<SelectListItem> ManuscriptStatuses { get; set; }
            = new List<SelectListItem>();

        [DataType(DataType.Date)]
        [Display(Name = "Acceptance Date")]
        public DateOnly? AcceptanceDate { get; set; }

        [Required(ErrorMessage = "NHLS applicant author position is required.")]
        [StringLength(20)]
        [Display(Name = "NHLS Applicant Author Position")]
        public string ApplicantAuthorPosition { get; set; } = string.Empty;

        public IEnumerable<SelectListItem> AuthorPositions { get; set; }
            = new List<SelectListItem>();

        // Structured author rows -> [apc].[Author]
        public List<AuthorInputModel> Authors { get; set; } = new();

        // Kept optional for backward compatibility when hydrating legacy rows
        [Display(Name = "Authors (Name, Sequence, Affiliation, NHLS Status, Contribution)")]
        public string AuthorsSummary { get; set; } = string.Empty;

        [Required(ErrorMessage = "NHLS affiliation wording is required.")]
        [StringLength(1000)]
        [Display(Name = "NHLS Affiliation Wording")]
        public string NhlsAffiliationWording { get; set; } = string.Empty;

        [StringLength(200)]
        [Display(Name = "Research Project / Ethics Reference (AARMS / AAR)")]
        public string ResearchEthicsReference { get; set; } = string.Empty;

        // ==========================================
        // SECTION C: JOURNAL AND PUBLISHER
        // ([apc].[ApplicationJournal])
        // ==========================================

        [Required(ErrorMessage = "Journal name is required.")]
        [StringLength(300)]
        [Display(Name = "Journal Name")]
        public string JournalName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Publisher is required.")]
        [StringLength(300)]
        [Display(Name = "Publisher")]
        public string PublisherName { get; set; } = string.Empty;

        [StringLength(21)]
        [RegularExpression(
            @"^(\d{4}-\d{3}[\dX](\s*/\s*\d{4}-\d{3}[\dX])?)?$",
            ErrorMessage = "Enter a valid ISSN/eISSN format (e.g., 1234-5678 or 1234-5678 / 8765-432X).")]
        [Display(Name = "ISSN / eISSN")]
        public string? IssnOrEissn { get; set; }

        [Required(ErrorMessage = "Journal website URL is required.")]
        [Url(ErrorMessage = "Please enter a valid URL.")]
        [StringLength(500)]
        [Display(Name = "Journal Website")]
        public string JournalWebsite { get; set; } = string.Empty;

        [Required(ErrorMessage = "Open-access model is required.")]
        [Display(Name = "Open-Access Model")]
        public string OpenAccessModel { get; set; } = string.Empty;

        public int? OpenAccessModelValueId =>
            int.TryParse(OpenAccessModel, out var id) ? id : null;

        public IEnumerable<SelectListItem> OpenAccessModels { get; set; }
            = new List<SelectListItem>();

        [Display(Name = "Indexing Claim")]
        public List<string> IndexingClaims { get; set; } = new List<string>();

        public string? IndexingClaimsJoined =>
            IndexingClaims is { Count: > 0 } ? string.Join("; ", IndexingClaims) : null;

        public IEnumerable<SelectListItem> IndexingClaimOptions { get; set; }
            = new List<SelectListItem>();

        [StringLength(40)]
        [Display(Name = "Journal Screening Outcome (Admin)")]
        public string JournalScreeningOutcome { get; set; } = string.Empty;

        public IEnumerable<SelectListItem> ScreeningOutcomes { get; set; }
            = new List<SelectListItem>();

        [Required(ErrorMessage = "Please indicate if a waiver or discount was requested.")]
        [Display(Name = "Waiver / Discount Requested")]
        public string WaiverDiscountRequested { get; set; } = string.Empty;

        public bool WaiverRequestedBool =>
            string.Equals(WaiverDiscountRequested, "Yes", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(WaiverDiscountRequested, "true", StringComparison.OrdinalIgnoreCase);

        [StringLength(1000)]
        [Display(Name = "Waiver / Discount Details")]
        public string WaiverDiscountDetails { get; set; } = string.Empty;

        // ==========================================
        // SECTION D & E: FUNDING, FEE & CO-FUNDING
        // ([apc].[ApplicationFee], [apc].[CofundingSource], [apc].[FundingCall], [apc].[FundingCap])
        // ==========================================

        public int? FundingCallId { get; set; }
        public int? FundingCapId { get; set; }

        [StringLength(80)]
        [Display(Name = "Invoice / Quotation Number")]
        public string InvoiceQuotationNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Invoice / quotation date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Invoice / Quotation Date")]
        public DateOnly? InvoiceQuotationDate { get; set; }

        [Required(ErrorMessage = "APC amount is required.")]
        [Range(0, double.MaxValue, ErrorMessage = "APC amount must be zero or greater.")]
        [Display(Name = "APC Amount")]
        public decimal? ApcAmount { get; set; }

        [Required(ErrorMessage = "Currency is required.")]
        [StringLength(3)]
        [Display(Name = "Currency (ISO)")]
        public string CurrencyCode { get; set; } = string.Empty;

        public string? NormalizedCurrencyCode =>
            string.IsNullOrWhiteSpace(CurrencyCode) ? null : CurrencyCode.Trim().ToUpperInvariant();

        public IEnumerable<SelectListItem> Currencies { get; set; }
            = new List<SelectListItem>();

        [Display(Name = "VAT / Tax Included")]
        public string VatTaxIncluded { get; set; } = string.Empty;

        public bool? VatIncludedBool =>
            string.IsNullOrWhiteSpace(VatTaxIncluded)
                ? null
                : (string.Equals(VatTaxIncluded, "Yes", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(VatTaxIncluded, "true", StringComparison.OrdinalIgnoreCase));

        [Range(0, double.MaxValue, ErrorMessage = "VAT / tax amount must be zero or greater.")]
        [Display(Name = "VAT / Tax Amount")]
        public decimal? VatTaxAmount { get; set; }

        [Required(ErrorMessage = "Discount / waiver amount is required (enter 0 if none).")]
        [Range(0, double.MaxValue, ErrorMessage = "Discount / waiver amount must be zero or greater.")]
        [Display(Name = "Discount / Waiver Amount")]
        public decimal? DiscountWaiverAmount { get; set; }

        [Required(ErrorMessage = "Other confirmed funding amount is required (enter 0 if none).")]
        [Range(0, double.MaxValue, ErrorMessage = "Other confirmed funding amount must be zero or greater.")]
        [Display(Name = "Other Confirmed Funding Amount")]
        public decimal? OtherConfirmedFundingAmount { get; set; }

        [StringLength(200)]
        [Display(Name = "Other Confirmed Funding Source")]
        public string OtherConfirmedFundingSource { get; set; } = string.Empty;

        [StringLength(40)]
        [Display(Name = "Co-Funding Source Type")]
        public string CofundingSourceType { get; set; } = "External";

        [Required(ErrorMessage = "Amount requested from NHLS is required.")]
        [Range(0, double.MaxValue, ErrorMessage = "Amount requested from NHLS must be zero or greater.")]
        [Display(Name = "Amount Requested from NHLS")]
        public decimal? AmountRequestedFromNhls { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "Exchange rate must be zero or greater.")]
        [Display(Name = "Exchange Rate")]
        public decimal? ExchangeRate { get; set; }

        [StringLength(120)]
        [Display(Name = "Exchange Rate Source")]
        public string ExchangeRateSource { get; set; } = string.Empty;

        [DataType(DataType.Date)]
        [Display(Name = "Exchange Rate Date")]
        public DateOnly? ExchangeRateDate { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "ZAR equivalent must be zero or greater.")]
        [Display(Name = "ZAR Equivalent")]
        public decimal? ZarEquivalent { get; set; }

        [Display(Name = "Proposed Cost Centre / Fund (Admin / Finance)")]
        public string ProposedCostCentreFund { get; set; } = string.Empty;

        public int? CostCentreId =>
            int.TryParse(ProposedCostCentreFund, out var id) ? id : null;

        public IEnumerable<SelectListItem> CostCentres { get; set; }
            = new List<SelectListItem>();

        // ==========================================
        // DECLARATIONS & CONFLICT / REVIEW
        // ([apc].[Declaration], [apc].[ConflictDeclaration], [apc].[ReviewAssignment])
        // ==========================================

        public int? ReviewAssignmentId { get; set; }

        [Display(Name = "Accuracy Declaration")]
        public bool AccuracyDeclaration { get; set; }

        [Display(Name = "Other Funding Declaration")]
        public bool OtherFundingDeclaration { get; set; }

        [Display(Name = "No Duplicate Claim Declaration")]
        public bool NoDuplicateClaimDeclaration { get; set; }

        [Display(Name = "Publication Ethics Declaration")]
        public bool PublicationEthicsDeclaration { get; set; }

        [Display(Name = "Consent / POPIA Notice Acknowledgement")]
        public bool PopiaConsentDeclaration { get; set; }

        [Display(Name = "Conflict of Interest")]
        public string ConflictOfInterest { get; set; } = string.Empty;

        public bool HasConflictOfInterest =>
            string.Equals(ConflictOfInterest, "Yes", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ConflictOfInterest, "true", StringComparison.OrdinalIgnoreCase);

        [StringLength(1000)]
        [Display(Name = "Conflict of Interest Details")]
        public string? ConflictOfInterestDetails { get; set; } = string.Empty;

        [StringLength(200)]
        [Display(Name = "Electronic Signature (Full Name)")]
        public string ElectronicSignatureName { get; set; } = string.Empty;

        [DataType(DataType.Date)]
        [Display(Name = "Signature Date")]
        public DateOnly? ElectronicSignatureDate { get; set; }

        [Display(Name = "Signature Affirmation")]
        public bool ElectronicSignatureAffirmation { get; set; }

        // ==========================================
        // SECTION F: ATTACHMENTS
        // ([apc].[Attachment] & [apc].[AttachmentVersion])
        // ==========================================

        [Display(Name = "Proof of Acceptance (PDF / Email Export)")]
        public IFormFile? ProofOfAcceptanceFile { get; set; }

        [Display(Name = "Publisher Invoice / Quotation (PDF)")]
        public IFormFile? PublisherInvoiceQuotationFile { get; set; }

        [Display(Name = "Manuscript or Accepted Version (PDF / DOCX)")]
        public IFormFile? ManuscriptFile { get; set; }

        [Display(Name = "Journal Evidence (PDF / URL)")]
        public IFormFile? JournalEvidenceFile { get; set; }

        [StringLength(500)]
        [Display(Name = "Journal Evidence URL")]
        public string JournalEvidenceUrl { get; set; } = string.Empty;

        [Display(Name = "HOD Endorsement (Portal Action / Document)")]
        public IFormFile? HodEndorsementFile { get; set; }

        [Display(Name = "Other Funding / Waiver Evidence (PDF / Email Export)")]
        public IFormFile? OtherFundingWaiverEvidenceFile { get; set; }

        [Display(Name = "Additional Supporting Document (Optional)")]
        public IFormFile? AdditionalSupportingDocumentFile { get; set; }

        public List<ExistingAttachmentItem> ExistingAttachments { get; set; }
            = new List<ExistingAttachmentItem>();

        public sealed class SavedAttachmentItem
        {
            public int DocumentTypeId { get; set; }
            public int VersionId { get; set; }
            public string FileName { get; set; } = string.Empty;
            public DateTime? UploadedAt { get; set; }
        }

        public List<SavedAttachmentItem> SavedAttachments { get; set; }
            = new List<SavedAttachmentItem>();

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            bool hasStructuredAuthors = Authors.Any(a => !string.IsNullOrWhiteSpace(a.FullName));
            bool hasLegacySummary = !string.IsNullOrWhiteSpace(AuthorsSummary);
            if (!hasStructuredAuthors && !hasLegacySummary)
            {
                yield return new ValidationResult(
                    "At least one author is required.",
                    new[] { nameof(Authors) });
            }

            if (HasConflictOfInterest && string.IsNullOrWhiteSpace(ConflictOfInterestDetails))
            {
                yield return new ValidationResult(
                    "Please provide conflict of interest details.",
                    new[] { nameof(ConflictOfInterestDetails) });
            }
        }
    }
}