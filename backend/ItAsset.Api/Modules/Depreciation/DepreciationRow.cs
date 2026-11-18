using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Depreciation;

/// <summary>One fiscal year of one asset, read from the SQL view <c>v_asset_depreciation</c> (also used by the reports).</summary>
public class DepreciationRow
{
    public Guid AssetId { get; set; }
    /// <summary>Fiscal year as a Gregorian year: the year in which it ends (1 Oct – 30 Sep).</summary>
    public int FiscalYear { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public decimal Amount { get; set; }
    public decimal AccumulatedEnd { get; set; }
    public decimal BookValueEnd { get; set; }
}

public sealed class DepreciationRowConfiguration : IEntityTypeConfiguration<DepreciationRow>
{
    public void Configure(EntityTypeBuilder<DepreciationRow> builder)
    {
        builder.HasNoKey();
        builder.ToView("v_asset_depreciation");
        builder.Property(r => r.AssetId).HasColumnName("asset_id");
        builder.Property(r => r.FiscalYear).HasColumnName("fiscal_year");
        builder.Property(r => r.PeriodStart).HasColumnName("period_start");
        builder.Property(r => r.PeriodEnd).HasColumnName("period_end");
        builder.Property(r => r.Amount).HasColumnName("amount");
        builder.Property(r => r.AccumulatedEnd).HasColumnName("accumulated_end");
        builder.Property(r => r.BookValueEnd).HasColumnName("book_value_end");
    }
}
