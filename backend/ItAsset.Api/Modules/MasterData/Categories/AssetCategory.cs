using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.MasterData.Categories;

public class AssetCategory : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public CategoryKind Kind { get; set; }
    /// <summary>Start of the government asset number, for example 7440-001.</summary>
    public string? GovCodePrefix { get; set; }
    public int UsefulLifeYears { get; set; }
    public int? MaintenanceIntervalMonths { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.Property(c => c.Code).HasMaxLength(MasterDataRules.MaxCodeLength);
        builder.Property(c => c.Name).HasMaxLength(MasterDataRules.MaxNameLength);
        builder.Property(c => c.GovCodePrefix).HasMaxLength(CategoryRules.MaxGovPrefixLength);
        builder.HasIndex(c => c.Code).IsUnique();
    }
}
