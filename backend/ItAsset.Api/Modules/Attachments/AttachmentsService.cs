using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Attachments;

public sealed record AttachmentFile(Stream Content, string ContentType, string FileName);

public sealed class AttachmentsService(AppDbContext db, StaffGuard guard)
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxPerAsset = 50;

    internal const string UnsupportedType = "รองรับเฉพาะรูปภาพ (JPG, PNG, WEBP) และไฟล์ PDF";

    public async Task<IReadOnlyList<AttachmentDto>> ListAsync(Guid assetId, CancellationToken ct)
    {
        if (!await db.Assets.AnyAsync(a => a.Id == assetId, ct))
        {
            throw new NotFoundException();
        }

        return await ListCoreAsync(assetId, ct);
    }

    /// <summary>The holder's view, by asset code as on their page: only while the asset is theirs and not disposed.</summary>
    public async Task<IReadOnlyList<AttachmentDto>> ListForHolderAsync(string assetCode, CancellationToken ct) =>
        await ListCoreAsync(await RequireHolderAsync(assetCode, ct), ct);

    public async Task<AttachmentDto> UploadAsync(Guid assetId, IFormFile file, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        if (file.Length == 0)
        {
            throw new ValidationFailedException("file", "กรุณาเลือกไฟล์");
        }

        if (file.Length > MaxFileBytes)
        {
            throw new ValidationFailedException("file", $"ไฟล์ต้องไม่เกิน {MaxFileBytes / 1024 / 1024} MB");
        }

        var asset = await db.Assets.AsNoTracking().Where(a => a.Id == assetId).Select(a => new { a.Status }).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        if (await db.Set<AssetAttachment>().CountAsync(a => a.AssetId == assetId, ct) >= MaxPerAsset)
        {
            throw new DomainException($"แนบไฟล์ได้ไม่เกิน {MaxPerAsset} ไฟล์ต่อทรัพย์สิน");
        }

        var data = new byte[file.Length];
        await using (var content = file.OpenReadStream())
        {
            await content.ReadExactlyAsync(data, ct);
        }

        var contentType = Sniff(data) ?? throw new ValidationFailedException("file", UnsupportedType);

        var attachment = new AssetAttachment
        {
            AssetId = assetId,
            FileName = CleanName(file.FileName, contentType),
            ContentType = contentType,
            SizeBytes = data.Length,
        };
        db.Add(attachment);
        db.Add(new AttachmentContent { AttachmentId = attachment.Id, Data = data });
        await db.SaveChangesAsync(ct);

        return ToDto(attachment);
    }

    public async Task<AttachmentFile> OpenAsync(Guid assetId, Guid attachmentId, CancellationToken ct)
    {
        var attachment = await FindAsync(assetId, attachmentId, ct);
        return await OpenAsync(attachment, ct);
    }

    public async Task<AttachmentFile> OpenForHolderAsync(string assetCode, Guid attachmentId, CancellationToken ct) =>
        await OpenAsync(await FindAsync(await RequireHolderAsync(assetCode, ct), attachmentId, ct), ct);

    public async Task DeleteAsync(Guid assetId, Guid attachmentId, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var attachment = await db.Set<AssetAttachment>().SingleOrDefaultAsync(a => a.Id == attachmentId && a.AssetId == assetId, ct)
            ?? throw new NotFoundException();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.AttachmentContents.Where(c => c.AttachmentId == attachmentId).ExecuteDeleteAsync(ct);
        db.Remove(attachment);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Only the types the asset page can show safely, recognised by their signature.</summary>
    public static string? Sniff(ReadOnlySpan<byte> header) => header switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        [0x25, 0x50, 0x44, 0x46, 0x2D, ..] => "application/pdf",
        _ => null,
    };

    /// <summary>The client's file name made safe to store and to offer on download; also used for contract files.</summary>
    internal static string CleanName(string? name, string contentType)
    {
        // Both separators: a name from Windows arrives with backslashes even on a Linux server.
        var baseName = (name ?? "").Replace('\\', '/').Split('/').Last().Trim();
        baseName = new string(baseName.Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or ':' or '*' or '?')).ToArray());
        if (baseName.Length == 0 || baseName.Trim('.').Length == 0)
        {
            baseName = "file" + contentType switch
            {
                "image/jpeg" => ".jpg",
                "image/png" => ".png",
                "image/webp" => ".webp",
                _ => ".pdf",
            };
        }

        return baseName.Length <= AssetAttachmentConfiguration.MaxFileNameLength
            ? baseName
            : baseName[^AssetAttachmentConfiguration.MaxFileNameLength..];
    }

    private async Task<Guid> RequireHolderAsync(string assetCode, CancellationToken ct)
    {
        var userId = (await guard.RequireActiveUserAsync(ct)).Id;
        var code = assetCode.Trim().ToUpperInvariant();
        // The same answer for "not yours" and "does not exist", so codes cannot be probed.
        return await db.Assets.AsNoTracking()
                   .Where(a => a.AssetCode == code && a.HolderUserId == userId && a.Status != AssetStatus.Disposed)
                   .Select(a => (Guid?)a.Id)
                   .SingleOrDefaultAsync(ct)
               ?? throw new NotFoundException();
    }

    private async Task<AssetAttachment> FindAsync(Guid assetId, Guid attachmentId, CancellationToken ct) =>
        await db.Set<AssetAttachment>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == attachmentId && a.AssetId == assetId, ct)
        ?? throw new NotFoundException();

    private async Task<AttachmentFile> OpenAsync(AssetAttachment attachment, CancellationToken ct)
    {
        var data = await db.AttachmentContents.AsNoTracking()
                .Where(c => c.AttachmentId == attachment.Id).Select(c => c.Data).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("ไม่พบไฟล์");
        return new AttachmentFile(new MemoryStream(data, writable: false), attachment.ContentType, attachment.FileName);
    }

    private async Task<IReadOnlyList<AttachmentDto>> ListCoreAsync(Guid assetId, CancellationToken ct) =>
        await db.Set<AssetAttachment>().AsNoTracking()
            .Where(a => a.AssetId == assetId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(ct);

    private static AttachmentDto ToDto(AssetAttachment a) => new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt);
}
