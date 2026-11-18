using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Locations;

public static class LocationsEndpoints
{
    private static readonly Expression<Func<Location, LocationDto>> ToDto =
        l => new LocationDto(l.Id, l.Code, l.Name, l.Building, l.Floor, l.Room, l.IsActive);

    public static void MapLocations(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/locations").WithTags("MasterData");

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).WithValidation<SaveLocationRequest>().RequireAuthorization(Policies.Staff);
        group.MapPut("/{id:guid}", UpdateAsync).WithValidation<SaveLocationRequest>().RequireAuthorization(Policies.Staff);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.Staff);
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] MasterDataQuery filter,
        [AsParameters] PageQuery page,
        AppDbContext db,
        CancellationToken ct)
    {
        var query = db.Locations.AsNoTracking();
        if (filter.IncludeInactive != true)
        {
            query = query.Where(l => l.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var pattern = LikePattern.Contains(filter.Q);
            query = query.Where(l => EF.Functions.ILike(l.Code, pattern) || EF.Functions.ILike(l.Name, pattern));
        }

        return Results.Ok(await query.OrderBy(l => l.Code).Select(ToDto).ToPagedResultAsync(page, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.AsNoTracking().Where(l => l.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);
        return location is null ? throw new NotFoundException() : Results.Ok(location);
    }

    private static async Task<IResult> CreateAsync(SaveLocationRequest request, AppDbContext db, CancellationToken ct)
    {
        var location = new Location();
        await ApplyAsync(location, request, db, ct);
        db.Locations.Add(location);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/locations/{location.Id}", ToDto.Compile()(location));
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveLocationRequest request, AppDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.SingleOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException();
        await ApplyAsync(location, request, db, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto.Compile()(location));
    }

    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var location = await db.Locations.SingleOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException();
        db.Locations.Remove(location);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task ApplyAsync(Location location, SaveLocationRequest request, AppDbContext db, CancellationToken ct)
    {
        var code = request.Code.Trim();
        if (await db.Locations.AnyAsync(l => l.Code == code && l.Id != location.Id, ct))
        {
            throw MasterDataRules.DuplicateCode(code);
        }

        location.Code = code;
        location.Name = request.Name.Trim();
        location.Building = TextNormalize.TrimToNull(request.Building);
        location.Floor = TextNormalize.TrimToNull(request.Floor);
        location.Room = TextNormalize.TrimToNull(request.Room);
        location.IsActive = request.IsActive;
    }
}
