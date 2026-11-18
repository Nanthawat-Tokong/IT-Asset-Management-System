using ItAsset.Api.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Persistence;

public static class PersistenceSetup
{
    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddScoped<StampInterceptor>();
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<IAuditWriter, AuditWriter>();

        // Configuration is read here, not at registration: WebApplicationFactory overrides only apply at Build().
        // Order matters: the audit row must see the values StampInterceptor has just set.
        services.AddDbContext<AppDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                provider.GetRequiredService<StampInterceptor>(),
                provider.GetRequiredService<AuditInterceptor>()));

        return services;
    }
}
