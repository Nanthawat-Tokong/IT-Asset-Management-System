using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Me;

/// <summary>What the person holding an asset may see. New fields must be safe for every user.</summary>
public sealed record MyAssetDetailDto(
    string AssetCode,
    string? GovAssetNo,
    string CategoryName,
    string Brand,
    string Model,
    string? SerialNumber,
    AssetStatus Status,
    string LocationName,
    string? DepartmentName,
    DateOnly? WarrantyEnd,
    string? ServiceDeskPhone);

public static class MeEndpoints
{
    public static RouteGroupBuilder MapMeEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/me").WithTags("Me");

        group.MapGet("/assets", async (
                [AsParameters] PageQuery page,
                ICurrentUser currentUser,
                AppDbContext db,
                CancellationToken ct) =>
            {
                var userId = currentUser.UserId ?? throw new NotFoundException();
                var assets = await db.Assets.AsNoTracking()
                    .Where(a => a.HolderUserId == userId && a.Status != AssetStatus.Disposed)
                    .OrderBy(a => a.AssetCode)
                    .Select(AssetsService.ToListItem)
                    .ToPagedResultAsync(page, ct);
                return Results.Ok(assets);
            });

        group.MapGet("/requests", async (
                [AsParameters] PageQuery page,
                LoansService loans,
                CancellationToken ct) =>
            Results.Ok(await loans.ListMineAsync(page, ct)));

        group.MapGet("/maintenance", async (
                [AsParameters] PageQuery page,
                MaintenanceService maintenance,
                CancellationToken ct) =>
            Results.Ok(await maintenance.ListMineAsync(page, ct)));

        // The answer is the same 404 for someone else's asset and for a code that does not exist,
        // so asset codes cannot be probed through this address.
        group.MapGet("/assets/by-code/{assetCode}", async (
                string assetCode,
                ICurrentUser currentUser,
                AppDbContext db,
                CancellationToken ct) =>
            {
                var userId = currentUser.UserId ?? throw new NotFoundException();
                var code = assetCode.Trim().ToUpperInvariant();
                var asset = await db.Assets.AsNoTracking()
                    .Where(a => a.AssetCode == code && a.HolderUserId == userId && a.Status != AssetStatus.Disposed)
                    .Select(a => new MyAssetDetailDto(
                        a.AssetCode,
                        a.GovAssetNo,
                        a.Category.Name,
                        a.Brand,
                        a.Model,
                        a.SerialNumber,
                        a.Status,
                        a.Location.Name,
                        a.Department != null ? a.Department.Name : null,
                        a.WarrantyEnd,
                        a.Vendor != null ? a.Vendor.ServiceDeskPhone : null))
                    .SingleOrDefaultAsync(ct);
                return asset is null ? throw new NotFoundException() : Results.Ok(asset);
            });

        return api;
    }
}
