using System;
using System.Collections.Generic;
using System.Linq;

namespace Service.Workflow
{
    public static class ApcRoleCodes
    {
        public const string Applicant = "Applicant";
        public const string CoAuthor = "CoAuthor";
        public const string Hod = "HOD";
        public const string AarAdmin = "AARAdmin";
        public const string ResearchManager = "ResearchManager";
        public const string FinanceOfficer = "FinanceOfficer";
        public const string SystemAdmin = "SystemAdmin";
        public const string Auditor = "Auditor";
    }

    public static class ApcStatusCodes
    {
        public const string Draft = "Draft";
        public const string Submitted = "Submitted";
        public const string UnderAdministrativeScreening = "UnderAdministrativeScreening";
        public const string ReturnedForCorrection = "ReturnedForCorrection";
        public const string Resubmitted = "Resubmitted";
        public const string AwaitingEndorsement = "AwaitingEndorsement";
        public const string UnderReview = "UnderReview";
        public const string AwaitingDecision = "AwaitingDecision";
        public const string Approved = "Approved";
        public const string PartiallyApproved = "PartiallyApproved";
        public const string Declined = "Declined";
        public const string Deferred = "Deferred";
        public const string Withdrawn = "Withdrawn";
        public const string FinanceVerification = "FinanceVerification";
        public const string PaymentInProcess = "PaymentInProcess";
        public const string Paid = "Paid";
        public const string AwaitingFinalPublicationEvidence = "AwaitingFinalPublicationEvidence";
        public const string Closed = "Closed";
    }

    public static class ApcActionCodes
    {
        public const string SaveDraft = "SaveDraft";
        public const string Submit = "Submit";
        public const string Resubmit = "Resubmit";
        public const string Withdraw = "Withdraw";
        public const string StartScreening = "StartScreening";
        public const string ReturnForCorrection = "ReturnForCorrection";
        public const string RejectIneligible = "RejectIneligible";
        public const string RouteToEndorsement = "RouteToEndorsement";
        public const string RouteToReview = "RouteToReview";
        public const string HodEndorse = "HodEndorse";
        public const string HodDecline = "HodDecline";
        public const string SubmitReviewRecommendation = "SubmitReviewRecommendation";
        public const string Approve = "Approve";
        public const string PartiallyApprove = "PartiallyApprove";
        public const string Decline = "Decline";
        public const string Defer = "Defer";
        public const string RequestClarification = "RequestClarification";
        public const string RouteToFinance = "RouteToFinance";
        public const string VerifyFinance = "VerifyFinance";
        public const string InitiatePayment = "InitiatePayment";
        public const string RecordPaid = "RecordPaid";
        public const string RequestFinalEvidence = "RequestFinalEvidence";
        public const string SubmitFinalEvidence = "SubmitFinalEvidence";
        public const string CloseCase = "CloseCase";
    }

    public sealed record WorkflowTransitionRule(
        string ActionCode,
        string ActionLabel,
        string ButtonCssClass,
        string IconClass,
        string[] AllowedFromStatuses,
        string TargetStatus,
        string[] AllowedRoles,
        string NextOwnerRole,
        bool LockRecord,
        bool RequiresRemarks,
        bool IsConfidentialNote,
        string DefaultNotificationMessage);

    public static class ApcWorkflowEngine
    {
        public static readonly IReadOnlyList<WorkflowTransitionRule> Rules =
        [
            new(
                ApcActionCodes.Submit,
                "Validate & Submit Application",
                "btn-success",
                "bi-send-check-fill",
                [ApcStatusCodes.Draft],
                ApcStatusCodes.Submitted,
                [ApcRoleCodes.Applicant],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Application validated and submitted by applicant. Routed to AAR Administrator for administrative screening."
            ),
            new(
                ApcActionCodes.Resubmit,
                "Resubmit Corrected Application",
                "btn-success",
                "bi-arrow-repeat",
                [ApcStatusCodes.ReturnedForCorrection],
                ApcStatusCodes.Resubmitted,
                [ApcRoleCodes.Applicant],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Applicant submitted requested corrections. Returned to AAR Administrator queue."
            ),
            new(
                ApcActionCodes.Withdraw,
                "Withdraw Application",
                "btn-outline-danger",
                "bi-x-octagon",
                [
                    ApcStatusCodes.Draft,
                    ApcStatusCodes.Submitted,
                    ApcStatusCodes.UnderAdministrativeScreening,
                    ApcStatusCodes.ReturnedForCorrection,
                    ApcStatusCodes.Resubmitted,
                    ApcStatusCodes.AwaitingEndorsement,
                    ApcStatusCodes.UnderReview,
                    ApcStatusCodes.AwaitingDecision
                ],
                ApcStatusCodes.Withdrawn,
                [ApcRoleCodes.Applicant],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application withdrawn by the applicant prior to disbursement."
            ),
            new(
                ApcActionCodes.StartScreening,
                "Begin Administrative Screening",
                "btn-primary",
                "bi-clipboard-check",
                [ApcStatusCodes.Submitted, ApcStatusCodes.Resubmitted],
                ApcStatusCodes.UnderAdministrativeScreening,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "AAR Administrator commenced eligibility and completeness screening."
            ),
            new(
                ApcActionCodes.ReturnForCorrection,
                "Return for Correction",
                "btn-warning",
                "bi-arrow-return-left",
                [
                    ApcStatusCodes.Submitted,
                    ApcStatusCodes.Resubmitted,
                    ApcStatusCodes.UnderAdministrativeScreening
                ],
                ApcStatusCodes.ReturnedForCorrection,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.Applicant,
                LockRecord: false,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "AAR Administrator returned the application for correction. Please update the flagged fields and resubmit."
            ),
            new(
                ApcActionCodes.RejectIneligible,
                "Reject (Ineligible)",
                "btn-danger",
                "bi-slash-circle",
                [ApcStatusCodes.UnderAdministrativeScreening],
                ApcStatusCodes.Declined,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.Applicant,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application declined during administrative screening due to eligibility/completeness criteria."
            ),
            new(
                ApcActionCodes.RouteToEndorsement,
                "Route to HOD / Supervisor Endorsement",
                "btn-info text-white",
                "bi-person-check",
                [ApcStatusCodes.UnderAdministrativeScreening],
                ApcStatusCodes.AwaitingEndorsement,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.Hod,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Administrative screening passed. Routed to HOD / Line Manager for endorsement."
            ),
            new(
                ApcActionCodes.RouteToReview,
                "Screening Passed -> Route to Review",
                "btn-success",
                "bi-forward-fill",
                [ApcStatusCodes.UnderAdministrativeScreening],
                ApcStatusCodes.UnderReview,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.ResearchManager,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Administrative screening passed. Routed to Research Manager / Reviewer for scientific & policy assessment."
            ),
            new(
                ApcActionCodes.HodEndorse,
                "Endorse Application (HOD)",
                "btn-success",
                "bi-check2-circle",
                [ApcStatusCodes.AwaitingEndorsement],
                ApcStatusCodes.UnderReview,
                [ApcRoleCodes.Hod],
                ApcRoleCodes.ResearchManager,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "HOD / Supervisor endorsed the application. Routed to Research Manager / Reviewer."
            ),
            new(
                ApcActionCodes.HodDecline,
                "Return / Do Not Endorse (HOD)",
                "btn-outline-danger",
                "bi-x-octagon",
                [ApcStatusCodes.AwaitingEndorsement],
                ApcStatusCodes.ReturnedForCorrection,
                [ApcRoleCodes.Hod],
                ApcRoleCodes.Applicant,
                LockRecord: false,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "HOD / Supervisor did not endorse the application and returned it with comments."
            ),
            new(
                ApcActionCodes.SubmitReviewRecommendation,
                "Submit Review & Move to Decision",
                "btn-primary",
                "bi-journal-check",
                [ApcStatusCodes.UnderReview],
                ApcStatusCodes.AwaitingDecision,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.ResearchManager,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: true,
                "Reviewer assessment and conflict-of-interest check completed. Ready for authorised approval decision."
            ),
            new(
                ApcActionCodes.Approve,
                "Approve Full Funding",
                "btn-success",
                "bi-award-fill",
                [ApcStatusCodes.UnderReview, ApcStatusCodes.AwaitingDecision],
                ApcStatusCodes.Approved,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.FinanceOfficer,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application APPROVED. Routed to Finance Officer for invoice and budget verification."
            ),
            new(
                ApcActionCodes.PartiallyApprove,
                "Partially Approve Funding",
                "btn-primary",
                "bi-pie-chart-fill",
                [ApcStatusCodes.UnderReview, ApcStatusCodes.AwaitingDecision],
                ApcStatusCodes.PartiallyApproved,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.FinanceOfficer,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application PARTIALLY APPROVED. Routed to Finance Officer for payable amount verification."
            ),
            new(
                ApcActionCodes.Decline,
                "Decline Application",
                "btn-danger",
                "bi-x-circle-fill",
                [ApcStatusCodes.UnderReview, ApcStatusCodes.AwaitingDecision],
                ApcStatusCodes.Declined,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.Applicant,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application DECLINED by authorised approver."
            ),
            new(
                ApcActionCodes.Defer,
                "Defer Decision",
                "btn-secondary",
                "bi-hourglass-split",
                [ApcStatusCodes.UnderReview, ApcStatusCodes.AwaitingDecision],
                ApcStatusCodes.Deferred,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Application decision DEFERRED pending additional cycle/budget consideration."
            ),
            new(
                ApcActionCodes.RequestClarification,
                "Request Applicant Clarification",
                "btn-warning",
                "bi-question-circle-fill",
                [ApcStatusCodes.UnderReview, ApcStatusCodes.AwaitingDecision],
                ApcStatusCodes.ReturnedForCorrection,
                [ApcRoleCodes.ResearchManager],
                ApcRoleCodes.Applicant,
                LockRecord: false,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Reviewer/Approver requested clarification from the applicant."
            ),
            new(
                ApcActionCodes.RouteToFinance,
                "Send to Finance Verification",
                "btn-primary",
                "bi-bank",
                [ApcStatusCodes.Approved, ApcStatusCodes.PartiallyApproved],
                ApcStatusCodes.FinanceVerification,
                [ApcRoleCodes.ResearchManager, ApcRoleCodes.AarAdmin],
                ApcRoleCodes.FinanceOfficer,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Routed to Finance Officer for vendor, tax, invoice, and cost centre verification."
            ),
            new(
                ApcActionCodes.VerifyFinance,
                "Confirm Finance Verification -> Payment in Process",
                "btn-success",
                "bi-cash-coin",
                [ApcStatusCodes.Approved, ApcStatusCodes.PartiallyApproved, ApcStatusCodes.FinanceVerification],
                ApcStatusCodes.PaymentInProcess,
                [ApcRoleCodes.FinanceOfficer],
                ApcRoleCodes.FinanceOfficer,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Finance verification complete (cost centre & payable amount confirmed). Payment processing initiated."
            ),
            new(
                ApcActionCodes.RecordPaid,
                "Record Payment Completed (Paid)",
                "btn-success",
                "bi-check-all",
                [ApcStatusCodes.PaymentInProcess],
                ApcStatusCodes.Paid,
                [ApcRoleCodes.FinanceOfficer],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: true,
                IsConfidentialNote: false,
                "Payment executed and remittance reference recorded."
            ),
            new(
                ApcActionCodes.RequestFinalEvidence,
                "Request Final Publication Evidence",
                "btn-info text-white",
                "bi-journal-bookmark-fill",
                [ApcStatusCodes.Paid],
                ApcStatusCodes.AwaitingFinalPublicationEvidence,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.Applicant,
                LockRecord: false,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Payment completed. Please upload final published article DOI and NHLS funding acknowledgement evidence."
            ),
            new(
                ApcActionCodes.SubmitFinalEvidence,
                "Submit Post-Award Publication Evidence",
                "btn-primary",
                "bi-cloud-upload-fill",
                [ApcStatusCodes.AwaitingFinalPublicationEvidence],
                ApcStatusCodes.Paid,
                [ApcRoleCodes.Applicant],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Applicant uploaded final publication DOI / acknowledgement evidence for AAR closure."
            ),
            new(
                ApcActionCodes.CloseCase,
                "Close Application Case",
                "btn-dark",
                "bi-archive-fill",
                [ApcStatusCodes.Paid, ApcStatusCodes.AwaitingFinalPublicationEvidence, ApcStatusCodes.Declined, ApcStatusCodes.Withdrawn],
                ApcStatusCodes.Closed,
                [ApcRoleCodes.AarAdmin],
                ApcRoleCodes.AarAdmin,
                LockRecord: true,
                RequiresRemarks: false,
                IsConfidentialNote: false,
                "Case formally closed by AAR Administrator."
            )
        ];

        public static IReadOnlyList<WorkflowTransitionRule> GetAvailableTransitions(
            string currentStatusCode,
            string roleCode,
            bool isApplicantOwner)
        {
            if (string.Equals(roleCode, ApcRoleCodes.SystemAdmin, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(roleCode, ApcRoleCodes.Auditor, StringComparison.OrdinalIgnoreCase))
            {
                return Array.Empty<WorkflowTransitionRule>();
            }

            return Rules.Where(r =>
                    r.AllowedFromStatuses.Any(s => string.Equals(s, currentStatusCode, StringComparison.OrdinalIgnoreCase)) &&
                    r.AllowedRoles.Any(role => string.Equals(role, roleCode, StringComparison.OrdinalIgnoreCase)) &&
                    (!string.Equals(roleCode, ApcRoleCodes.Applicant, StringComparison.OrdinalIgnoreCase) || isApplicantOwner))
                .ToList();
        }
    }
}