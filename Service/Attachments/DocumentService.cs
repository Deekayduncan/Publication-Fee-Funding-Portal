using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Data.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Service.Attachments
{
    public sealed class DocumentService : IDocumentService
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xlsx", ".csv", ".png", ".jpg", ".jpeg", ".eml", ".msg"
        };

        private const long MaxBytes = 30L * 1024L * 1024L;

        private readonly ApcDbContext _db;
        private readonly string _documentsRoot;

        public DocumentService(ApcDbContext db, IConfiguration configuration)
        {
            _db = db;
            _documentsRoot = configuration["Storage:DocumentsRootPath"]
                ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "ApcPortalDocuments");
        }

        public async Task SaveApplicationDocumentsAsync(
            int applicationId,
            IReadOnlyDictionary<int, IFormFile?> filesByDocumentType,
            int? uploadedByUserId,
            CancellationToken cancellationToken = default)
        {
            foreach (var (docTypeId, file) in filesByDocumentType)
            {
                if (file is { Length: > 0 })
                {
                    await SaveSingleDocumentVersionAsync(applicationId, docTypeId, file, uploadedByUserId, cancellationToken);
                }
            }
        }

        private async Task SaveSingleDocumentVersionAsync(
            int applicationId,
            int documentTypeId,
            IFormFile file,
            int? uploadedByUserId,
            CancellationToken cancellationToken)
        {
            if (file.Length > MaxBytes)
                throw new InvalidOperationException($"File '{file.FileName}' exceeds the 30 MB limit.");

            var safeName = Path.GetFileName(file.FileName);
            var ext = Path.GetExtension(safeName);
            if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
                throw new InvalidOperationException($"File type '{ext}' is not allowed.");

            var attachment = await _db.Attachments
                .FirstOrDefaultAsync(a =>
                    a.ApplicationId == applicationId &&
                    a.DocumentTypeId == documentTypeId &&
                    !a.IsDeleted,
                    cancellationToken);

            var nextVersionNo = attachment is null ? 1 : attachment.CurrentVersionNo + 1;

            if (attachment is null)
            {
                attachment = new AttachmentEntity
                {
                    ApplicationId = applicationId,
                    DocumentTypeId = documentTypeId,
                    CurrentVersionNo = nextVersionNo,
                    IsDeleted = false
                };
                _db.Attachments.Add(attachment);
                await _db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                attachment.CurrentVersionNo = nextVersionNo;
            }

            var folder = Path.Combine(
                _documentsRoot,
                applicationId.ToString(),
                attachment.AttachmentId.ToString());
            Directory.CreateDirectory(folder);

            var diskFileName = $"v{nextVersionNo}_{Guid.NewGuid():N}{ext}";
            var fullDiskPath = Path.Combine(folder, diskFileName);

            string sha256Hex;
            await using (var source = file.OpenReadStream())
            await using (var dest = new FileStream(fullDiskPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var sha256 = SHA256.Create())
            using (var crypto = new CryptoStream(source, sha256, CryptoStreamMode.Read))
            {
                await crypto.CopyToAsync(dest, cancellationToken);
                sha256.TransformFinalBlock([], 0, 0);
                sha256Hex = Convert.ToHexString(sha256.Hash!).ToLowerInvariant();
            }

            var contentType = string.IsNullOrWhiteSpace(file.ContentType)
                ? ResolveContentType(ext)
                : file.ContentType;
            var resolvedUploadedByUserId = uploadedByUserId
                ?? throw new InvalidOperationException("UploadedByUserId is required to save an attachment version.");

            var version = new AttachmentVersionEntity
            {
                AttachmentId = attachment.AttachmentId,
                VersionNo = nextVersionNo,
                FileName = safeName,
                ContentType = contentType,
                SizeBytes = file.Length,
                StoragePath = Path.GetRelativePath(_documentsRoot, fullDiskPath).Replace('\\', '/'),
                Sha256 = sha256Hex,
                ScanStatus = "Clean",
                ScanDetail = "Saved with application",
                UploadedByUserId = resolvedUploadedByUserId,
                UploadedAt = DateTime.UtcNow
            };

            _db.AttachmentVersions.Add(version);
            await _db.SaveChangesAsync(cancellationToken);
        }

        public async Task<List<ExistingAttachmentItem>> GetApplicationDocumentsAsync(
            int applicationId,
            CancellationToken cancellationToken = default)
        {
            return await (
                from a in _db.Attachments.AsNoTracking()
                join v in _db.AttachmentVersions.AsNoTracking()
                    on new { a.AttachmentId, VersionNo = a.CurrentVersionNo }
                    equals new { v.AttachmentId, v.VersionNo }
                where a.ApplicationId == applicationId && !a.IsDeleted
                orderby a.DocumentTypeId
                select new ExistingAttachmentItem
                {
                    AttachmentId = a.AttachmentId,
                    AttachmentVersionId = v.AttachmentVersionId,
                    DocumentTypeId = a.DocumentTypeId,
                    VersionNo = v.VersionNo,
                    FileName = v.FileName,
                    ContentType = v.ContentType,
                    SizeBytes = v.SizeBytes,
                    ScanStatus = v.ScanStatus,
                    UploadedAt = v.UploadedAt
                })
                .ToListAsync(cancellationToken);
        }

        public async Task<DocumentStreamPayload?> OpenDocumentAsync(
            int attachmentVersionId,
            bool forceDownload,
            CancellationToken cancellationToken = default)
        {
            var row = await (
                from v in _db.AttachmentVersions.AsNoTracking()
                join a in _db.Attachments.AsNoTracking()
                    on v.AttachmentId equals a.AttachmentId
                where v.AttachmentVersionId == attachmentVersionId && !a.IsDeleted
                select new
                {
                    v.FileName,
                    v.ContentType,
                    v.StoragePath
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (row is null)
                return null;

            var rootFull = Path.GetFullPath(_documentsRoot);
            var targetFull = Path.GetFullPath(Path.Combine(rootFull, row.StoragePath));

            if (!targetFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return null;

            if (!File.Exists(targetFull))
                return null;

            var stream = new FileStream(targetFull, FileMode.Open, FileAccess.Read, FileShare.Read);
            var inline = !forceDownload && (
                row.ContentType.StartsWith("application/pdf", StringComparison.OrdinalIgnoreCase) ||
                row.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                row.ContentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase));

            return new DocumentStreamPayload(
                Stream: stream,
                ContentType: row.ContentType,
                FileName: Path.GetFileName(row.FileName),
                Inline: inline);
        }

        private static string ResolveContentType(string ext) => ext.ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".doc" => "application/msword",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".csv" => "text/csv",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".eml" => "message/rfc822",
            _ => "application/octet-stream"
        };
    }
}