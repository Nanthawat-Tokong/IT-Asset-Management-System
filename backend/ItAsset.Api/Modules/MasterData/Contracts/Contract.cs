using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.MasterData.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.MasterData.Contracts;

public class Contract : Entity
{
    public string ContractNo { get; set; } = "";
    public Guid VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? Description { get; set; }
}

public sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.Property(c => c.ContractNo).HasMaxLength(ContractRules.MaxContractNoLength);
        builder.Property(c => c.Description).HasMaxLength(ContractRules.MaxDescriptionLength);
        builder.HasIndex(c => c.ContractNo).IsUnique();
        builder.HasOne(c => c.Vendor).WithMany().HasForeignKey(c => c.VendorId);
    }
}
