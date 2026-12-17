using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Disposals;

public static class DisposalEndpoints
{
    public static IServiceCollection AddDisposalsModule(this IServiceCollection services)
    {
        services.AddScoped<DisposalService>();
        return services;
    }

    public static RouteGroupBuilder MapDisposalEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").WithTags("Disposals").RequireAuthorization(Policies.Staff);

        group.MapPost("/{id:guid}/dispose", async (Guid id, DisposeAssetRequest request, DisposalService disposals, CancellationToken ct) =>
                Results.Ok(await disposals.DisposeAsync(id, request, ct)))
            .WithValidation<DisposeAssetRequest>();

        group.MapGet("/{id:guid}/disposal", async (Guid id, DisposalService disposals, CancellationToken ct) =>
            Results.Ok(await disposals.GetAsync(id, ct)));

        return api;
    }
}
