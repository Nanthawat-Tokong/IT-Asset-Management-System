using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Attachments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Contracts;

/// <summary>Files of a contract, under <c>/contracts/{id}/attachments</c>; Staff only, like contracts themselves.</summary>
public static class ContractAttachmentsEndpoints
{
    public const int MaxPerContract = 20;

    public static void MapContractAttachments(this RouteGroupBuilder contracts)
    {
        var group = contracts.MapGroup("/{contractId:guid}/attachments");

        group.MapGet("/", ListAsync);

        // Bearer tokens, not cookies, authorise uploads, so the form needs no antiforgery token.
        group.MapPost("/", UploadAsync)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(AttachmentsService.MaxFileBytes + UploadLimits.FormOverheadBytes));

        group.MapGet("/{attachmentId:guid}", DownloadAsync);
        group.MapDelete("/{attachmentId:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(Guid contractId, AppDbContext db, CancellationToken ct)
    {
        await RequireContractAsync(contractId, db, ct);
        return Results.Ok(await db.ContractAttachments.AsNoTracking()
            .Where(a => a.ContractId == contractId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(ct));
    }

    private static async Task<IResult> UploadAsync(Guid contractId, IFormFile? file, AppDbContext db, StaffGuard guard, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        if (file is null || file.Length == 0)
        {
            throw new ValidationFailedException("file", "กรุณาเลือกไฟล์");
        }

        if (file.Length > AttachmentsService.MaxFileBytes)
        {
            throw new ValidationFailedException("file", $"ไฟล์ต้องไม่เกิน {AttachmentsService.MaxFileBytes / 1024 / 1024} MB");
        }

        await RequireContractAsync(contractId, db, ct);
        if (await db.ContractAttachments.CountAsync(a => a.ContractId == contractId, ct) >= MaxPerContract)
        {
            throw new DomainException($"แนบไฟล์ได้ไม่เกิน {MaxPerContract} ไฟล์ต่อสัญญา");
        }

        var data = new byte[file.Length];
        await using (var content = file.OpenReadStream())
        {
            await content.ReadExactlyAsync(data, ct);
        }

        var contentType = AttachmentsService.Sniff(data)
            ?? throw new ValidationFailedException("file", AttachmentsService.UnsupportedType);
        var attachment = new ContractAttachment
        {
            ContractId = contractId,
            FileName = AttachmentsService.CleanName(file.FileName, contentType),
            ContentType = contentType,
            SizeBytes = data.Length,
        };
        db.Add(attachment);
        db.Add(new ContractAttachmentContent { AttachmentId = attachment.Id, Data = data });
        await db.SaveChangesAsync(ct);

        return Results.Created(
            $"/api/v1/contracts/{contractId}/attachments/{attachment.Id}",
            new AttachmentDto(attachment.Id, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.CreatedAt));
    }

    private static async Task<IResult> DownloadAsync(Guid contractId, Guid attachmentId, AppDbContext db, HttpResponse response, CancellationToken ct)
    {
        var attachment = await db.ContractAttachments.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == attachmentId && a.ContractId == contractId, ct)
            ?? throw new NotFoundException();
        var data = await db.ContractAttachmentContents.AsNoTracking()
                .Where(c => c.AttachmentId == attachmentId).Select(c => c.Data).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("ไม่พบไฟล์");
        return AttachmentsEndpoints.Download(
            new AttachmentFile(new MemoryStream(data, writable: false), attachment.ContentType, attachment.FileName), response);
    }

    private static async Task<IResult> DeleteAsync(Guid contractId, Guid attachmentId, AppDbContext db, StaffGuard guard, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var attachment = await db.ContractAttachments.SingleOrDefaultAsync(a => a.Id == attachmentId && a.ContractId == contractId, ct)
            ?? throw new NotFoundException();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.ContractAttachmentContents.Where(c => c.AttachmentId == attachmentId).ExecuteDeleteAsync(ct);
        db.Remove(attachment);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task RequireContractAsync(Guid contractId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Contracts.AnyAsync(c => c.Id == contractId, ct))
        {
            throw new NotFoundException();
        }
    }
}
