using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ItAsset.Api.Infrastructure.Auth;

public static class RateLimiting
{
    public const string LoginPolicy = "login";

    private const int DefaultLoginPermitPerMinute = 10;

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = configuration.GetValue("RateLimit:LoginPermitPerMinute", DefaultLoginPermitPerMinute),
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }
}
