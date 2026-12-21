using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Service.Attachments
{
    public sealed class ExistingAttachmentItem
    {
        public int AttachmentId { get; set; }
        public int AttachmentVersionId { get; set; }
        public int DocumentTypeId { get; set; }
        public int VersionNo { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string ScanStatus { get; set; } = string.Empty;
        public DateTime UploadedAt { get; set; }
    }

    public static class SectionFDocumentTypes
    {
        public const int ProofOfAcceptance = 1;
        public const int PublisherInvoiceQuotation = 2;
        public const int ManuscriptOrAcceptedVersion = 3;
        public const int JournalEvidence = 4;
        public const int HodEndorsement = 5;
        public const int OtherFundingWaiverEvidence = 6;
        public const int AdditionalSupportingDocument = 7;
    }

    public sealed record DocumentStreamPayload(
        Stream Stream,
        string ContentType,
        string FileName,
        bool Inline);

    public interface IDocumentService
    {
        Task SaveApplicationDocumentsAsync(
            int applicationId,
            IReadOnlyDictionary<int, IFormFile?> filesByDocumentType,
            int? uploadedByUserId,
            CancellationToken cancellationToken = default);

        Task<List<ExistingAttachmentItem>> GetApplicationDocumentsAsync(
            int applicationId,
            CancellationToken cancellationToken = default);

        Task<DocumentStreamPayload?> OpenDocumentAsync(
            int attachmentVersionId,
            bool forceDownload,
            CancellationToken cancellationToken = default);
    }
}