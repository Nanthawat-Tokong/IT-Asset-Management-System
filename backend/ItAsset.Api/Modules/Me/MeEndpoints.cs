using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Assets;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Me;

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

        return api;
    }
}
