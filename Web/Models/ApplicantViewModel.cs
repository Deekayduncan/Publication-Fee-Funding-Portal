using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Web.Models
{
    public class ApplicantProfileViewModel
    {
        // ==========================================
        // SECTION A: APPLICANT PROFILE
        // ==========================================
        [Required(ErrorMessage = "Employee/personnel number is required.")]
        [Display(Name = "Employee / Personnel Number")]
        public string EmployeeNumber { get; set; }

        [Required(ErrorMessage = "Full name is required.")]
        [Display(Name = "Full Name")]
        public string FullName { get; set; }

        [Required(ErrorMessage = "NHLS email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid NHLS email address.")]
        [Display(Name = "NHLS Email")]
        public string NhlsEmail { get; set; }

        [Required(ErrorMessage = "Please select a business unit, institute, or academic division.")]
        [Display(Name = "Business Unit / Institute / Academic Division")]
        public string BusinessUnitId { get; set; }
        public IEnumerable<SelectListItem> BusinessUnits { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Please select a department or discipline.")]
        [Display(Name = "Department / Discipline")]
        public string DepartmentId { get; set; }
        public IEnumerable<SelectListItem> Departments { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Please select a province or site.")]
        [Display(Name = "Province / Site")]
        public string ProvinceSiteId { get; set; }
        public IEnumerable<SelectListItem> ProvinceSites { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Please specify your position or designation.")]
        [Display(Name = "Position / Designation")]
        public string PositionDesignation { get; set; }
        public IEnumerable<SelectListItem> Positions { get; set; } = new List<SelectListItem>();

        [Display(Name = "Manager / HOD ID")]
        public string ManagerHodId { get; set; }

        [Display(Name = "Manager / HOD Details")]
        public string ManagerHodDisplay { get; set; }

        [RegularExpression(@"^\d{4}-\d{4}-\d{4}-\d{3}[\dX]$",
            ErrorMessage = "ORCID must follow the 16-digit format: 0000-0000-0000-0000 (last character may be X).")]
        [Display(Name = "ORCID iD")]
        public string Orcid { get; set; }

        // ==========================================
        // SECTION B: ARTICLE AND AUTHORSHIP
        // ==========================================
        [Required(ErrorMessage = "Manuscript title is required.")]
        [Display(Name = "Manuscript Title")]
        public string ManuscriptTitle { get; set; }

        [Required(ErrorMessage = "Publication type is required.")]
        [Display(Name = "Publication Type")]
        public string PublicationType { get; set; }
        public IEnumerable<SelectListItem> PublicationTypes { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Abstract / summary is required.")]
        [Display(Name = "Abstract / Summary")]
        public string AbstractSummary { get; set; }

        [Display(Name = "Manuscript Reference / DOI")]
        public string ManuscriptReferenceDoi { get; set; }

        [Required(ErrorMessage = "Application / manuscript status is required.")]
        [Display(Name = "Application / Manuscript Status")]
        public string ManuscriptStatus { get; set; }
        public IEnumerable<SelectListItem> ManuscriptStatuses { get; set; } = new List<SelectListItem>();

        [DataType(DataType.Date)]
        [Display(Name = "Acceptance Date")]
        public DateTime? AcceptanceDate { get; set; }

        [Required(ErrorMessage = "NHLS applicant author position is required.")]
        [Display(Name = "NHLS Applicant Author Position")]
        public string ApplicantAuthorPosition { get; set; }
        public IEnumerable<SelectListItem> AuthorPositions { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Authors details are required.")]
        [Display(Name = "Authors (Name, Sequence, Affiliation, NHLS Status, Contribution)")]
        public string AuthorsSummary { get; set; }

        [Required(ErrorMessage = "NHLS affiliation wording is required.")]
        [Display(Name = "NHLS Affiliation Wording")]
        public string NhlsAffiliationWording { get; set; }

        [Display(Name = "Research Project / Ethics Reference (AARMS / AAR)")]
        public string ResearchEthicsReference { get; set; }

        // ==========================================
        // SECTION C: JOURNAL AND PUBLISHER
        // ==========================================
        [Required(ErrorMessage = "Journal name is required.")]
        [Display(Name = "Journal Name")]
        public string JournalName { get; set; }

        [Required(ErrorMessage = "Publisher is required.")]
        [Display(Name = "Publisher")]
        public string PublisherName { get; set; }

        [RegularExpression(@"^\d{4}-\d{3}[\dX](\s*/\s*\d{4}-\d{3}[\dX])?$",
            ErrorMessage = "Enter a valid ISSN/eISSN format (e.g., 1234-5678 or 1234-5678 / 8765-432X).")]
        [Display(Name = "ISSN / eISSN")]
        public string IssnOrEissn { get; set; }

        [Required(ErrorMessage = "Journal website URL is required.")]
        [Url(ErrorMessage = "Please enter a valid URL.")]
        [Display(Name = "Journal Website")]
        public string JournalWebsite { get; set; }

        [Required(ErrorMessage = "Open-access model is required.")]
        [Display(Name = "Open-Access Model")]
        public string OpenAccessModel { get; set; }
        public IEnumerable<SelectListItem> OpenAccessModels { get; set; } = new List<SelectListItem>();

        [Display(Name = "Indexing Claim")]
        public List<string> IndexingClaims { get; set; } = new List<string>();
        public IEnumerable<SelectListItem> IndexingClaimOptions { get; set; } = new List<SelectListItem>();

        [Display(Name = "Journal Screening Outcome (Admin)")]
        public string JournalScreeningOutcome { get; set; }
        public IEnumerable<SelectListItem> ScreeningOutcomes { get; set; } = new List<SelectListItem>();

        [Required(ErrorMessage = "Please indicate if a waiver or discount was requested.")]
        [Display(Name = "Waiver / Discount Requested")]
        public string WaiverDiscountRequested { get; set; }

        [Display(Name = "Waiver / Discount Details")]
        public string WaiverDiscountDetails { get; set; }

        // ==========================================
        // SECTION D: FUNDING AND FEE
        // ==========================================
        [Display(Name = "Invoice / Quotation Number")]
        public string InvoiceQuotationNumber { get; set; }

        [Required(ErrorMessage = "Invoice / quotation date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Invoice / Quotation Date")]
        public DateTime? InvoiceQuotationDate { get; set; }

        [Required(ErrorMessage = "APC amount is required.")]
        [Display(Name = "APC Amount")]
        public decimal? ApcAmount { get; set; }

        [Required(ErrorMessage = "Currency is required.")]
        [Display(Name = "Currency (ISO)")]
        public string CurrencyCode { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; } = new List<SelectListItem>();

        [Display(Name = "VAT / Tax Included")]
        public string VatTaxIncluded { get; set; }

        [Display(Name = "VAT / Tax Amount")]
        public decimal? VatTaxAmount { get; set; }

        [Required(ErrorMessage = "Discount / waiver amount is required (enter 0 if none).")]
        [Display(Name = "Discount / Waiver Amount")]
        public decimal? DiscountWaiverAmount { get; set; }

        [Required(ErrorMessage = "Other confirmed funding amount is required (enter 0 if none).")]
        [Display(Name = "Other Confirmed Funding Amount")]
        public decimal? OtherConfirmedFundingAmount { get; set; }

        [Display(Name = "Other Confirmed Funding Source")]
        public string OtherConfirmedFundingSource { get; set; }

        [Required(ErrorMessage = "Amount requested from NHLS is required.")]
        [Display(Name = "Amount Requested from NHLS")]
        public decimal? AmountRequestedFromNhls { get; set; }

        [Display(Name = "Exchange Rate")]
        public decimal? ExchangeRate { get; set; }

        [Display(Name = "Exchange Rate Source")]
        public string ExchangeRateSource { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Exchange Rate Date")]
        public DateTime? ExchangeRateDate { get; set; }

        [Display(Name = "ZAR Equivalent")]
        public decimal? ZarEquivalent { get; set; }

        [Display(Name = "Proposed Cost Centre / Fund (Admin / Finance)")]
        public string ProposedCostCentreFund { get; set; }
        public IEnumerable<SelectListItem> CostCentres { get; set; } = new List<SelectListItem>();

        // ==========================================
        // SECTION E: DECLARATIONS
        // ==========================================
        [Required(ErrorMessage = "Accuracy declaration is required.")]
        [Display(Name = "Accuracy Declaration")]
        public bool AccuracyDeclaration { get; set; }

        [Required(ErrorMessage = "Other funding declaration is required.")]
        [Display(Name = "Other Funding Declaration")]
        public bool OtherFundingDeclaration { get; set; }

        [Required(ErrorMessage = "No duplicate claim declaration is required.")]
        [Display(Name = "No Duplicate Claim Declaration")]
        public bool NoDuplicateClaimDeclaration { get; set; }

        [Required(ErrorMessage = "Publication ethics declaration is required.")]
        [Display(Name = "Publication Ethics Declaration")]
        public bool PublicationEthicsDeclaration { get; set; }

        [Required(ErrorMessage = "Consent / POPIA notice acknowledgement is required.")]
        [Display(Name = "Consent / POPIA Notice Acknowledgement")]
        public bool PopiaConsentDeclaration { get; set; }

        [Required(ErrorMessage = "Conflict of interest response is required.")]
        [Display(Name = "Conflict of Interest")]
        public string ConflictOfInterest { get; set; }

        [Display(Name = "Conflict of Interest Details")]
        public string ConflictOfInterestDetails { get; set; }

        [Required(ErrorMessage = "Electronic signature name is required.")]
        [Display(Name = "Electronic Signature (Full Name)")]
        public string ElectronicSignatureName { get; set; }

        [Required(ErrorMessage = "Electronic signature date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Signature Date")]
        public DateTime? ElectronicSignatureDate { get; set; }

        [Required(ErrorMessage = "Signature affirmation is required.")]
        [Display(Name = "Signature Affirmation")]
        public bool ElectronicSignatureAffirmation { get; set; }

        // ==========================================
        // SECTION F: ATTACHMENTS
        // ==========================================
        [Display(Name = "Proof of Acceptance (PDF / Email Export)")]
        public IFormFile ProofOfAcceptanceFile { get; set; }

        [Required(ErrorMessage = "Publisher invoice / quotation (PDF) is required.")]
        [Display(Name = "Publisher Invoice / Quotation (PDF)")]
        public IFormFile PublisherInvoiceQuotationFile { get; set; }

        [Required(ErrorMessage = "Manuscript or accepted version (PDF / DOCX) is required.")]
        [Display(Name = "Manuscript or Accepted Version (PDF / DOCX)")]
        public IFormFile ManuscriptFile { get; set; }

        [Display(Name = "Journal Evidence (PDF / URL)")]
        public IFormFile JournalEvidenceFile { get; set; }

        [Display(Name = "Journal Evidence URL")]
        public string JournalEvidenceUrl { get; set; }

        [Display(Name = "HOD Endorsement (Portal Action / Document)")]
        public IFormFile HodEndorsementFile { get; set; }

        [Display(Name = "Other Funding / Waiver Evidence (PDF / Email Export)")]
        public IFormFile OtherFundingWaiverEvidenceFile { get; set; }

        [Display(Name = "Additional Supporting Document (Optional)")]
        public IFormFile AdditionalSupportingDocumentFile { get; set; }
    }
}