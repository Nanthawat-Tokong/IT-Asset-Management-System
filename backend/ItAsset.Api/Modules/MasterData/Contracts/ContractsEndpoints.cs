using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Contracts;

public static class ContractsEndpoints
{
    private static readonly Expression<Func<Contract, ContractDto>> ToDto = c => new ContractDto(
        c.Id,
        c.ContractNo,
        c.VendorId,
        c.Vendor.Name,
        c.StartDate,
        c.EndDate,
        c.Description);

    public static void MapContracts(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/contracts").WithTags("MasterData").RequireAuthorization(Policies.Staff);

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).WithValidation<SaveContractRequest>();
        group.MapPut("/{id:guid}", UpdateAsync).WithValidation<SaveContractRequest>();
        group.MapDelete("/{id:guid}", DeleteAsync);
        group.MapContractAttachments();
    }

    private static async Task<IResult> ListAsync(
        string? q,
        Guid? vendorId,
        [AsParameters] PageQuery page,
        AppDbContext db,
        CancellationToken ct)
    {
        var query = db.Contracts.AsNoTracking();
        if (vendorId is { } id)
        {
            query = query.Where(c => c.VendorId == id);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = LikePattern.Contains(q);
            query = query.Where(c => EF.Functions.ILike(c.ContractNo, pattern));
        }

        return Results.Ok(await query.OrderBy(c => c.ContractNo).Select(ToDto).ToPagedResultAsync(page, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, AppDbContext db, CancellationToken ct) =>
        Results.Ok(await ReadAsync(id, db, ct));

    private static async Task<IResult> CreateAsync(SaveContractRequest request, AppDbContext db, CancellationToken ct)
    {
        var contract = new Contract();
        await ApplyAsync(contract, request, db, ct);
        db.Contracts.Add(contract);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/contracts/{contract.Id}", await ReadAsync(contract.Id, db, ct));
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveContractRequest request, AppDbContext db, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
        await ApplyAsync(contract, request, db, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await ReadAsync(id, db, ct));
    }

    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
        // Its files go with it; each removed file row is audited (their bytes never are).
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var files = await db.ContractAttachments.Where(a => a.ContractId == id).ToListAsync(ct);
        var fileIds = files.Select(f => f.Id).ToList();
        await db.ContractAttachmentContents.Where(c => fileIds.Contains(c.AttachmentId)).ExecuteDeleteAsync(ct);
        db.ContractAttachments.RemoveRange(files);
        db.Contracts.Remove(contract);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<ContractDto> ReadAsync(Guid id, AppDbContext db, CancellationToken ct) =>
        await db.Contracts.AsNoTracking().Where(c => c.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();

    private static async Task ApplyAsync(Contract contract, SaveContractRequest request, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Vendors.AnyAsync(v => v.Id == request.VendorId, ct))
        {
            throw new ValidationFailedException("vendorId", "ไม่พบผู้ขายที่เลือก");
        }

        var contractNo = TextNormalize.CollapseSpaces(request.ContractNo);
        if (await db.Contracts.AnyAsync(c => c.ContractNo == contractNo && c.Id != contract.Id, ct))
        {
            throw new DomainException($"เลขที่สัญญา '{contractNo}' มีอยู่แล้ว");
        }

        contract.ContractNo = contractNo;
        contract.VendorId = request.VendorId;
        contract.StartDate = request.StartDate;
        contract.EndDate = request.EndDate;
        contract.Description = TextNormalize.TrimToNull(request.Description);
    }
}
