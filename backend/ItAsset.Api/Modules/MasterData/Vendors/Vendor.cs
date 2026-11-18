using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.MasterData.Vendors;

public class Vendor : Entity
{
    public string Name { get; set; } = "";
    public string? VendorCode { get; set; }
    public string? ServiceDeskPhone { get; set; }
    public string? Email { get; set; }
    public string? ContactNote { get; set; }
}

public sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.Property(v => v.Name).HasMaxLength(MasterDataRules.MaxNameLength);
        builder.Property(v => v.VendorCode).HasMaxLength(VendorRules.MaxCodeLength);
        builder.Property(v => v.ServiceDeskPhone).HasMaxLength(VendorRules.MaxPhoneLength);
        builder.Property(v => v.Email).HasMaxLength(VendorRules.MaxEmailLength);
        builder.Property(v => v.ContactNote).HasMaxLength(VendorRules.MaxNoteLength);
        builder.HasIndex(v => v.Name).IsUnique();
        // PostgreSQL treats NULLs as distinct, so many vendors may have no code.
        builder.HasIndex(v => v.VendorCode).IsUnique();
    }
}
