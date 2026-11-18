using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Assets;

public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.Property(a => a.AssetCode).HasMaxLength(AssetRules.MaxAssetCodeLength);
        builder.Property(a => a.GovAssetNo).HasMaxLength(AssetRules.MaxGovAssetNoLength);
        builder.Property(a => a.Brand).HasMaxLength(AssetRules.MaxBrandLength);
        builder.Property(a => a.Model).HasMaxLength(AssetRules.MaxModelLength);
        builder.Property(a => a.Spec).HasMaxLength(AssetRules.MaxSpecLength);
        builder.Property(a => a.SerialNumber).HasMaxLength(AssetRules.MaxSerialLength);
        builder.Property(a => a.LicenseKey).HasMaxLength(AssetRules.MaxLicenseKeyLength);
        builder.Property(a => a.QrRaw).HasMaxLength(AssetRules.MaxQrRawLength);
        builder.Property(a => a.Notes).HasMaxLength(AssetRules.MaxNotesLength);
        builder.Property(a => a.PurchasePrice).HasPrecision(AssetRules.PricePrecision, AssetRules.PriceScale);
        builder.Property(a => a.RowVersion).IsRowVersion().HasColumnName("xmin");

        builder.HasIndex(a => a.AssetCode).IsUnique();
        builder.HasIndex(a => a.SerialNumber).IsUnique().HasFilter("serial_number IS NOT NULL");
        builder.HasIndex(a => a.GovAssetNo).IsUnique().HasFilter("gov_asset_no IS NOT NULL");
        builder.HasIndex(a => a.Status);
        builder.HasIndex(a => a.HolderUserId);

        builder.HasOne(a => a.Category).WithMany().HasForeignKey(a => a.CategoryId);
        builder.HasOne(a => a.Vendor).WithMany().HasForeignKey(a => a.VendorId);
        builder.HasOne(a => a.Contract).WithMany().HasForeignKey(a => a.ContractId);
        builder.HasOne(a => a.Location).WithMany().HasForeignKey(a => a.LocationId);
        builder.HasOne(a => a.Department).WithMany().HasForeignKey(a => a.DepartmentId);
        builder.HasOne(a => a.Holder).WithMany().HasForeignKey(a => a.HolderUserId);
    }
}
