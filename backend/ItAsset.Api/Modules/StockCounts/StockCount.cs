using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.StockCounts;

public enum StockCountStatus
{
    Open,
    Closed,
}

public enum StockCountResult
{
    Pending,
    Found,
    Misplaced,
    Missing,
}

public static class StockCountRules
{
    public const int MaxNameLength = 200;
}

/// <summary>One stock-take round. Only one round can be open at a time.</summary>
public class StockCount : Entity
{
    public string Name { get; set; } = "";
    public int FiscalYear { get; set; }
    public StockCountStatus Status { get; set; } = StockCountStatus.Open;
    public Guid OpenedBy { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
}

/// <summary>One asset inside a round, with where it was expected and what the scan found.</summary>
public class StockCountItem : Entity
{
    public Guid StockCountId { get; set; }
    public StockCount StockCount { get; set; } = null!;
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public Guid ExpectedLocationId { get; set; }
    public StockCountResult Result { get; set; } = StockCountResult.Pending;
    public Guid? FoundLocationId { get; set; }
    public Guid? ScannedBy { get; set; }
    public DateTimeOffset? ScannedAt { get; set; }
    public string? RawScan { get; set; }
}

public sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> builder)
    {
        builder.ToTable("stock_counts");
        builder.Property(s => s.Name).HasMaxLength(StockCountRules.MaxNameLength);
        // The database itself refuses a second open round, so two simultaneous openings cannot both win.
        builder.HasIndex(s => s.Status).IsUnique().HasFilter("status = 'OPEN'").HasDatabaseName("ux_stock_counts_one_open");
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.OpenedBy);
    }
}

public sealed class StockCountItemConfiguration : IEntityTypeConfiguration<StockCountItem>
{
    public void Configure(EntityTypeBuilder<StockCountItem> builder)
    {
        builder.ToTable("stock_count_items");
        builder.Property(i => i.RawScan).HasMaxLength(AssetRules.MaxQrRawLength);
        builder.HasIndex(i => new { i.StockCountId, i.AssetId }).IsUnique();
        builder.HasIndex(i => new { i.StockCountId, i.Result });
        builder.HasOne(i => i.StockCount).WithMany().HasForeignKey(i => i.StockCountId);
        builder.HasOne(i => i.Asset).WithMany().HasForeignKey(i => i.AssetId);
        builder.HasOne<Location>().WithMany().HasForeignKey(i => i.ExpectedLocationId);
        builder.HasOne<Location>().WithMany().HasForeignKey(i => i.FoundLocationId);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.ScannedBy);
    }
}
