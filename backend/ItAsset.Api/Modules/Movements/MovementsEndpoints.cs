using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Movements;

public static class MovementsEndpoints
{
    public static IServiceCollection AddMovementsModule(this IServiceCollection services)
    {
        services.AddScoped<MovementsService>();
        services.AddScoped<BulkMovementsService>();
        return services;
    }

    public static RouteGroupBuilder MapMovementsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").WithTags("Movements").RequireAuthorization(Policies.Staff);

        group.MapPost("/{id:guid}/assign", async (Guid id, AssignAssetRequest request, MovementsService movements, CancellationToken ct) =>
                Results.Ok(await movements.AssignAsync(id, request, ct)))
            .WithValidation<AssignAssetRequest>();

        group.MapPost("/{id:guid}/unassign", async (Guid id, UnassignAssetRequest request, MovementsService movements, CancellationToken ct) =>
                Results.Ok(await movements.UnassignAsync(id, request, ct)))
            .WithValidation<UnassignAssetRequest>();

        group.MapPost("/{id:guid}/transfer", async (Guid id, TransferAssetRequest request, MovementsService movements, CancellationToken ct) =>
                Results.Ok(await movements.TransferAsync(id, request, ct)))
            .WithValidation<TransferAssetRequest>();

        group.MapGet("/{id:guid}/movements", async (Guid id, [AsParameters] PageQuery page, MovementsService movements, CancellationToken ct) =>
            Results.Ok(await movements.ListAsync(id, page, ct)));

        // Bulk: a preview that changes nothing, then the action itself. Each asset passes or is skipped on its own.
        var bulk = api.MapGroup("/assets/bulk").WithTags("Movements").RequireAuthorization(Policies.Staff);

        bulk.MapPost("/transfer/preview", async (BulkTransferRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.PreviewTransferAsync(request, ct)))
            .WithValidation<BulkTransferRequest>();

        bulk.MapPost("/assign/preview", async (BulkAssignRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.PreviewAssignAsync(request, ct)))
            .WithValidation<BulkAssignRequest>();

        bulk.MapPost("/unassign/preview", async (BulkUnassignRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.PreviewUnassignAsync(request, ct)))
            .WithValidation<BulkUnassignRequest>();

        bulk.MapPost("/transfer", async (BulkTransferRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.ExecuteTransferAsync(request, ct)))
            .WithValidation<BulkTransferRequest>();

        bulk.MapPost("/assign", async (BulkAssignRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.ExecuteAssignAsync(request, ct)))
            .WithValidation<BulkAssignRequest>();

        bulk.MapPost("/unassign", async (BulkUnassignRequest request, BulkMovementsService service, CancellationToken ct) =>
                Results.Ok(await service.ExecuteUnassignAsync(request, ct)))
            .WithValidation<BulkUnassignRequest>();

        return api;
    }
}
