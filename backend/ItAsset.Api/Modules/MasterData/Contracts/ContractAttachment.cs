using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItAsset.Api.Modules.MasterData.Contracts;

/// <summary>
/// A document kept with a contract, such as the signed contract or its annex. The bytes are in
/// <see cref="ContractAttachmentContent"/>, so listing files never loads them. Same file rules as asset attachments.
/// </summary>
public class ContractAttachment : Entity
{
    public Guid ContractId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
}

/// <summary>The bytes of one contract file, in their own table.</summary>
public class ContractAttachmentContent
{
    public Guid AttachmentId { get; set; }
    public byte[] Data { get; set; } = [];
}

public sealed class ContractAttachmentConfiguration : IEntityTypeConfiguration<ContractAttachment>
{
    public void Configure(EntityTypeBuilder<ContractAttachment> builder)
    {
        builder.ToTable("contract_attachments");
        builder.Property(a => a.FileName).HasMaxLength(AssetAttachmentConfiguration.MaxFileNameLength);
        builder.Property(a => a.ContentType).HasMaxLength(100);
        // Every key is Restrict (AppDbContext): deleting a contract removes its files itself, see ContractsEndpoints.
        builder.HasOne<Contract>().WithMany().HasForeignKey(a => a.ContractId);
        builder.HasIndex(a => a.ContractId);
    }
}

public sealed class ContractAttachmentContentConfiguration : IEntityTypeConfiguration<ContractAttachmentContent>
{
    public void Configure(EntityTypeBuilder<ContractAttachmentContent> builder)
    {
        builder.ToTable("contract_attachment_contents");
        builder.HasKey(c => c.AttachmentId);
        builder.HasOne<ContractAttachment>().WithOne().HasForeignKey<ContractAttachmentContent>(c => c.AttachmentId);
    }
}
