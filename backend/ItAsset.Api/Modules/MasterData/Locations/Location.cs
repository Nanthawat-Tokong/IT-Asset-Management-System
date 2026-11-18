using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.MasterData.Locations;

public class Location : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Building { get; set; }
    public string? Floor { get; set; }
    public string? Room { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.Property(l => l.Code).HasMaxLength(MasterDataRules.MaxCodeLength);
        builder.Property(l => l.Name).HasMaxLength(MasterDataRules.MaxNameLength);
        builder.Property(l => l.Building).HasMaxLength(LocationRules.MaxPartLength);
        builder.Property(l => l.Floor).HasMaxLength(LocationRules.MaxPartLength);
        builder.Property(l => l.Room).HasMaxLength(LocationRules.MaxPartLength);
        builder.HasIndex(l => l.Code).IsUnique();
    }
}
