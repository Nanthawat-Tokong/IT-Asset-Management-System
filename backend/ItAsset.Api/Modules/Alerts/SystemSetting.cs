using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Alerts;

/// <summary>A key-value system setting, e.g. <c>alert.thresholds_days</c> = <c>[90,30,7]</c>.</summary>
public class SystemSetting : Entity
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.Property(s => s.Key).HasMaxLength(100);
        builder.Property(s => s.Value).HasMaxLength(1000);
        builder.HasIndex(s => s.Key).IsUnique();
    }
}
