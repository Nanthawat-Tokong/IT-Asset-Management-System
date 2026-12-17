using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Movements;

public static class MovementRules
{
    public const int MaxNoteLength = 500;

    /// <summary>Most assets one bulk request may name, the same ceiling as one QR label sheet.</summary>
    public const int MaxBulkAssets = 200;
}

/// <summary>One change of holder, place or department. Written in the same transaction as the asset change.</summary>
public class AssetMovement : Entity
{
    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public MovementType Type { get; set; }
    public Guid? FromHolderId { get; set; }
    public Guid? ToHolderId { get; set; }
    public Guid? FromLocationId { get; set; }
    public Guid? ToLocationId { get; set; }
    public Guid? FromDepartmentId { get; set; }
    public Guid? ToDepartmentId { get; set; }
    public Guid? LoanRequestId { get; set; }
    public Guid PerformedBy { get; set; }
    public DateTimeOffset PerformedAt { get; set; }
    public string? Note { get; set; }
}

public sealed class AssetMovementConfiguration : IEntityTypeConfiguration<AssetMovement>
{
    public void Configure(EntityTypeBuilder<AssetMovement> builder)
    {
        builder.Property(m => m.Note).HasMaxLength(MovementRules.MaxNoteLength);
        builder.HasIndex(m => new { m.AssetId, m.PerformedAt });
        builder.HasOne(m => m.Asset).WithMany().HasForeignKey(m => m.AssetId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.FromHolderId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.ToHolderId);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.PerformedBy);
        builder.HasOne<Location>().WithMany().HasForeignKey(m => m.FromLocationId);
        builder.HasOne<Location>().WithMany().HasForeignKey(m => m.ToLocationId);
        builder.HasOne<Department>().WithMany().HasForeignKey(m => m.FromDepartmentId);
        builder.HasOne<Department>().WithMany().HasForeignKey(m => m.ToDepartmentId);
        builder.HasOne<LoanRequest>().WithMany().HasForeignKey(m => m.LoanRequestId);
    }
}
