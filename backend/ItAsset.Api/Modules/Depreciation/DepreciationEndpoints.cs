using ItAsset.Api.Infrastructure.Auth;

namespace ItAsset.Api.Modules.Depreciation;

public static class DepreciationEndpoints
{
    public static IServiceCollection AddDepreciationModule(this IServiceCollection services)
    {
        services.AddScoped<DepreciationService>();
        return services;
    }

    public static RouteGroupBuilder MapDepreciationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").WithTags("Depreciation").RequireAuthorization(Policies.Staff);

        group.MapGet("/{id:guid}/depreciation", async (Guid id, DepreciationService depreciation, CancellationToken ct) =>
            Results.Ok(await depreciation.GetAsync(id, ct)));

        return api;
    }
}
