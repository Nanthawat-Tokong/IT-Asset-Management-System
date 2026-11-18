using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Vendors;

public static class VendorsEndpoints
{
    private static readonly Expression<Func<Vendor, VendorDto>> ToDto =
        v => new VendorDto(v.Id, v.Name, v.VendorCode, v.ServiceDeskPhone, v.Email, v.ContactNote);

    public static void MapVendors(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/vendors").WithTags("MasterData");

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).WithValidation<SaveVendorRequest>().RequireAuthorization(Policies.Staff);
        group.MapPut("/{id:guid}", UpdateAsync).WithValidation<SaveVendorRequest>().RequireAuthorization(Policies.Staff);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.Staff);
    }

    private static async Task<IResult> ListAsync(string? q, [AsParameters] PageQuery page, AppDbContext db, CancellationToken ct)
    {
        var query = db.Vendors.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = LikePattern.Contains(q);
            query = query.Where(v =>
                EF.Functions.ILike(v.Name, pattern)
                || (v.VendorCode != null && EF.Functions.ILike(v.VendorCode, pattern)));
        }

        return Results.Ok(await query.OrderBy(v => v.Name).Select(ToDto).ToPagedResultAsync(page, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var vendor = await db.Vendors.AsNoTracking().Where(v => v.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);
        return vendor is null ? throw new NotFoundException() : Results.Ok(vendor);
    }

    private static async Task<IResult> CreateAsync(SaveVendorRequest request, AppDbContext db, CancellationToken ct)
    {
        var vendor = new Vendor();
        await ApplyAsync(vendor, request, db, ct);
        db.Vendors.Add(vendor);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/vendors/{vendor.Id}", ToDto.Compile()(vendor));
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveVendorRequest request, AppDbContext db, CancellationToken ct)
    {
        var vendor = await db.Vendors.SingleOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException();
        await ApplyAsync(vendor, request, db, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto.Compile()(vendor));
    }

    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var vendor = await db.Vendors.SingleOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException();
        db.Vendors.Remove(vendor);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task ApplyAsync(Vendor vendor, SaveVendorRequest request, AppDbContext db, CancellationToken ct)
    {
        var name = TextNormalize.CollapseSpaces(request.Name);
        if (await db.Vendors.AnyAsync(v => v.Name == name && v.Id != vendor.Id, ct))
        {
            throw new DomainException($"ผู้ขาย '{name}' มีอยู่แล้ว");
        }

        var code = TextNormalize.TrimToNull(request.VendorCode);
        if (code is not null && await db.Vendors.AnyAsync(v => v.VendorCode == code && v.Id != vendor.Id, ct))
        {
            throw new DomainException($"รหัสผู้ขาย '{code}' มีอยู่แล้ว");
        }

        vendor.Name = name;
        vendor.VendorCode = code;
        vendor.ServiceDeskPhone = TextNormalize.TrimToNull(request.ServiceDeskPhone);
        vendor.Email = TextNormalize.TrimToNull(request.Email);
        vendor.ContactNote = TextNormalize.TrimToNull(request.ContactNote);
    }
}
