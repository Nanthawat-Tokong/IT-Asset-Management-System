using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Movements;

public static class MovementsEndpoints
{
    public static IServiceCollection AddMovementsModule(this IServiceCollection services)
    {
        services.AddScoped<MovementsService>();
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

        return api;
    }
}
