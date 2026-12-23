using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.Loans;

public static class LoanRules
{
    public const int MaxPurposeLength = 500;
    public const int MaxNoteLength = 500;
}

public class LoanRequest : Entity
{
    public Guid RequesterId { get; set; }
    public User Requester { get; set; } = null!;
    public Guid CategoryId { get; set; }
    public AssetCategory Category { get; set; } = null!;
    /// <summary>Chosen by staff when the request is approved.</summary>
    public Guid? AssetId { get; set; }
    public Asset? Asset { get; set; }
    public string Purpose { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly DueDate { get; set; }
    public LoanStatus Status { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }

    /// <summary>While the borrower offers the asset to someone else: who. Cleared when the offer is answered or withdrawn.</summary>
    public Guid? HandoverToId { get; set; }
    public User? HandoverTo { get; set; }
    public string? HandoverNote { get; set; }
    public DateTimeOffset? HandoverOfferedAt { get; set; }

    /// <summary>On a loan that began by accepting a handover: the loan it came from.</summary>
    public Guid? HandedOverFromId { get; set; }
}

public sealed class LoanRequestConfiguration : IEntityTypeConfiguration<LoanRequest>
{
    public void Configure(EntityTypeBuilder<LoanRequest> builder)
    {
        builder.Property(l => l.Purpose).HasMaxLength(LoanRules.MaxPurposeLength);
        builder.Property(l => l.DecisionNote).HasMaxLength(LoanRules.MaxNoteLength);
        builder.HasIndex(l => l.Status);
        builder.HasIndex(l => l.RequesterId);
        builder.HasOne(l => l.Requester).WithMany().HasForeignKey(l => l.RequesterId);
        builder.HasOne(l => l.Category).WithMany().HasForeignKey(l => l.CategoryId);
        builder.HasOne(l => l.Asset).WithMany().HasForeignKey(l => l.AssetId);
        builder.HasOne<User>().WithMany().HasForeignKey(l => l.DecidedBy);
        builder.Property(l => l.HandoverNote).HasMaxLength(LoanRules.MaxNoteLength);
        builder.HasOne(l => l.HandoverTo).WithMany().HasForeignKey(l => l.HandoverToId);
        builder.HasIndex(l => l.HandoverToId);
        builder.HasOne<LoanRequest>().WithMany().HasForeignKey(l => l.HandedOverFromId);
    }
}
