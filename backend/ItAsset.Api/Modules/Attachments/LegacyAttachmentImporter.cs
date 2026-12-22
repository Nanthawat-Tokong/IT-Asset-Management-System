using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Attachments;

public sealed class AttachmentOptions
{
    public const string Section = "Attachments";

    /// <summary>The folder that held the files before they moved into the database. Only read, by the importer; blank to skip it.</summary>
    public string Root { get; set; } = "";
}

/// <summary>
/// Copies files from the old attachments folder into the database when the API starts. The folder itself is left
/// untouched. A file that cannot be read stays marked, and is tried again on the next start.
/// </summary>
public sealed class LegacyAttachmentImporter(
    AppDbContext db, IOptions<AttachmentOptions> options, ILogger<LegacyAttachmentImporter> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Root) || !Directory.Exists(options.Value.Root))
        {
            return;
        }

        var root = Path.GetFullPath(options.Value.Root);
        var waiting = await db.AssetAttachments.AsNoTracking()
            .Where(a => a.StorageKey != null)
            .Select(a => new { a.Id, a.StorageKey, a.SizeBytes })
            .ToListAsync(ct);
        var moved = 0;
        foreach (var attachment in waiting)
        {
            var path = Path.GetFullPath(Path.Combine(root, attachment.StorageKey!));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
            {
                logger.LogWarning("Attachment {AttachmentId} has no file in the old folder", attachment.Id);
                continue;
            }

            byte[] data;
            try
            {
                data = await File.ReadAllBytesAsync(path, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not read the file of attachment {AttachmentId}", attachment.Id);
                continue;
            }

            if (data.LongLength != attachment.SizeBytes)
            {
                logger.LogWarning("The file of attachment {AttachmentId} is not the size that was uploaded", attachment.Id);
                continue;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.Add(new AttachmentContent { AttachmentId = attachment.Id, Data = data });
            await db.SaveChangesAsync(ct);
            await db.AssetAttachments.Where(a => a.Id == attachment.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.StorageKey, (string?)null), ct);
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
            moved++;
        }

        if (moved > 0)
        {
            logger.LogInformation("Moved {Count} attachment files into the database", moved);
        }
    }
}
