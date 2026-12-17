using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.StockCounts;

public sealed record StockCountItemQuery(string? Result);

public static class StockCountsEndpoints
{
    public static IServiceCollection AddStockCountsModule(this IServiceCollection services)
    {
        services.AddScoped<StockCountsService>();
        return services;
    }

    public static RouteGroupBuilder MapStockCountsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/stock-counts").WithTags("StockCounts").RequireAuthorization(Policies.Staff);

        group.MapPost("/", async (OpenStockCountRequest request, StockCountsService counts, CancellationToken ct) =>
            {
                var created = await counts.OpenAsync(request, ct);
                return Results.Created($"/api/v1/stock-counts/{created.Id}", created);
            })
            .WithValidation<OpenStockCountRequest>();

        group.MapGet("/", async ([AsParameters] PageQuery page, StockCountsService counts, CancellationToken ct) =>
            Results.Ok(await counts.ListAsync(page, ct)));

        group.MapGet("/{id:guid}", async (Guid id, StockCountsService counts, CancellationToken ct) =>
            Results.Ok(await counts.GetAsync(id, ct)));

        group.MapPost("/{id:guid}/close", async (Guid id, StockCountsService counts, CancellationToken ct) =>
            Results.Ok(await counts.CloseAsync(id, ct)));

        group.MapPost("/{id:guid}/scans", async (Guid id, ScanRequest request, StockCountsService counts, CancellationToken ct) =>
                Results.Ok(await counts.ScanAsync(id, request, ct)))
            .WithValidation<ScanRequest>();

        group.MapGet("/{id:guid}/items", async (Guid id, [AsParameters] StockCountItemQuery filter, [AsParameters] PageQuery page, StockCountsService counts, CancellationToken ct) =>
            Results.Ok(await counts.ListItemsAsync(id, filter.Result, page, ct)));

        return api;
    }
}
