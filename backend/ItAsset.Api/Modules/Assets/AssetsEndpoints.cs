using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets.Qr;

namespace ItAsset.Api.Modules.Assets;

public static class AssetsEndpoints
{
    public static IServiceCollection AddAssetsModule(this IServiceCollection services)
    {
        services.AddScoped<AssetCodeGenerator>();
        services.AddScoped<AssetsService>();
        services.AddScoped<QrMatchingService>();
        return services;
    }

    public static RouteGroupBuilder MapAssetsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").WithTags("Assets").RequireAuthorization(Policies.Staff);

        group.MapGet("/", async (
                [AsParameters] AssetListQuery filter,
                [AsParameters] PageQuery page,
                AssetsService assets,
                CancellationToken ct) =>
            Results.Ok(await assets.ListAsync(filter, page, ct)));

        group.MapGet("/gov-asset-no/next", async (Guid categoryId, DateOnly? purchaseDate, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.ProposeGovAssetNoAsync(categoryId, purchaseDate, ct)));

        group.MapPost("/parse-qr", async (ParseQrRequest request, QrMatchingService matching, CancellationToken ct) =>
                Results.Ok(await matching.MatchAsync(QrTextParser.Parse(request.Text), ct)))
            .WithValidation<ParseQrRequest>();

        group.MapPost("/", async (CreateAssetRequest request, AssetsService assets, CancellationToken ct) =>
            {
                var created = await assets.CreateAsync(request, ct);
                return Results.Created($"/api/v1/assets/{created.Id}", created);
            })
            .WithValidation<CreateAssetRequest>();

        group.MapGet("/{id:guid}", async (Guid id, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.GetAsync(id, ct)));

        group.MapGet("/by-code/{assetCode}", async (string assetCode, AssetsService assets, CancellationToken ct) =>
            Results.Ok(await assets.GetByCodeAsync(assetCode, ct)));

        group.MapPut("/{id:guid}", async (Guid id, UpdateAssetRequest request, AssetsService assets, CancellationToken ct) =>
                Results.Ok(await assets.UpdateAsync(id, request, ct)))
            .WithValidation<UpdateAssetRequest>();

        return api;
    }
}
