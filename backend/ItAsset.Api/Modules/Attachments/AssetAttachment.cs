using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Attachments;

/// <summary>A photo or document kept with an asset. The bytes live in the attachment store, never in the database.</summary>
public class AssetAttachment : Entity
{
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;

    /// <summary>The name shown and offered on download: the client's name without any folder part.</summary>
    public string FileName { get; set; } = "";

    /// <summary>Decided from the file's first bytes, not from what the client claimed.</summary>
    public string ContentType { get; set; } = "";

    public long SizeBytes { get; set; }

    /// <summary>Path inside the store, built from the id only. Never derived from the file name.</summary>
    public string StorageKey { get; set; } = "";
}

public sealed class AssetAttachmentConfiguration : IEntityTypeConfiguration<AssetAttachment>
{
    public const int MaxFileNameLength = 200;

    public void Configure(EntityTypeBuilder<AssetAttachment> builder)
    {
        builder.ToTable("asset_attachments");
        builder.Property(a => a.FileName).HasMaxLength(MaxFileNameLength);
        builder.Property(a => a.ContentType).HasMaxLength(100);
        builder.Property(a => a.StorageKey).HasMaxLength(200);
        builder.HasIndex(a => a.StorageKey).IsUnique();
        builder.HasOne(a => a.Asset).WithMany().HasForeignKey(a => a.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.AssetId);
    }
}

public sealed record AttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset CreatedAt);
