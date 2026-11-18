using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Disposals;

public enum DisposalMethod
{
    Sale,
    Auction,
    Exchange,
    TransferOut,
    Destroy,
}

public static class DisposalRules
{
    public const int MaxTextLength = 1000;
    public const int MaxDocNoLength = 100;
    public const int MoneyPrecision = 14;
    public const int MoneyScale = 2;
}

/// <summary>The end of an asset's life. One per asset; the asset is locked once this exists.</summary>
public class Disposal : Entity
{
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public DisposalMethod Method { get; set; }
    public string Reason { get; set; } = "";
    public string ApprovalDocNo { get; set; } = "";
    public DateOnly DisposedAt { get; set; }
    public decimal? BookValueAtDisposal { get; set; }
    public decimal? Proceeds { get; set; }
    public Guid PerformedBy { get; set; }
}

public sealed class DisposalConfiguration : IEntityTypeConfiguration<Disposal>
{
    public void Configure(EntityTypeBuilder<Disposal> builder)
    {
        builder.ToTable("disposals");
        builder.Property(d => d.Reason).HasMaxLength(DisposalRules.MaxTextLength);
        builder.Property(d => d.ApprovalDocNo).HasMaxLength(DisposalRules.MaxDocNoLength);
        builder.Property(d => d.BookValueAtDisposal).HasPrecision(DisposalRules.MoneyPrecision, DisposalRules.MoneyScale);
        builder.Property(d => d.Proceeds).HasPrecision(DisposalRules.MoneyPrecision, DisposalRules.MoneyScale);
        builder.HasIndex(d => d.AssetId).IsUnique();
        builder.HasOne(d => d.Asset).WithMany().HasForeignKey(d => d.AssetId);
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.PerformedBy);
    }
}
