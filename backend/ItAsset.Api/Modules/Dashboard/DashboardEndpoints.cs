using ItAsset.Api.Infrastructure.Auth;

namespace ItAsset.Api.Modules.Dashboard;

public static class DashboardEndpoints
{
    public static IServiceCollection AddDashboardModule(this IServiceCollection services)
    {
        services.AddScoped<DashboardService>();
        return services;
    }

    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder api)
    {
        api.MapGroup("/dashboard").WithTags("Dashboard").RequireAuthorization(Policies.Staff)
            .MapGet("/summary", async (DashboardService dashboard, CancellationToken ct) => Results.Ok(await dashboard.GetAsync(ct)));
        return api;
    }
}
