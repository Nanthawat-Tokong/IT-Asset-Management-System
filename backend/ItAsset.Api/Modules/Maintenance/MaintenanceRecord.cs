using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Maintenance;

public static class MaintenanceRules
{
    public const int MaxTextLength = 1000;
    public const int MaxTicketNoLength = 100;
    public const int CostPrecision = 14;
    public const int CostScale = 2;
}

public class MaintenanceRecord : Entity
{
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public MaintenanceKind Kind { get; set; }
    public string Symptom { get; set; } = "";
    public MaintenanceStatus Status { get; set; }
    public Guid ReportedBy { get; set; }
    public Guid? AssignedTo { get; set; }
    public string? VendorTicketNo { get; set; }
    public decimal? Cost { get; set; }
    public string? Resolution { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class MaintenanceRecordConfiguration : IEntityTypeConfiguration<MaintenanceRecord>
{
    public void Configure(EntityTypeBuilder<MaintenanceRecord> builder)
    {
        builder.Property(m => m.Symptom).HasMaxLength(MaintenanceRules.MaxTextLength);
        builder.Property(m => m.Resolution).HasMaxLength(MaintenanceRules.MaxTextLength);
        builder.Property(m => m.VendorTicketNo).HasMaxLength(MaintenanceRules.MaxTicketNoLength);
        builder.Property(m => m.Cost).HasPrecision(MaintenanceRules.CostPrecision, MaintenanceRules.CostScale);
        builder.HasIndex(m => new { m.AssetId, m.Status });
        builder.HasIndex(m => m.Status);
        builder.HasOne(m => m.Asset).WithMany().HasForeignKey(m => m.AssetId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.ReportedBy);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.AssignedTo);
    }
}
