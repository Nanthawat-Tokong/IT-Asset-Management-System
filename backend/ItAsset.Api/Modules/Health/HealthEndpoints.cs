using ItAsset.Api.Infrastructure.Persistence;

namespace ItAsset.Api.Modules.Health;

public static class HealthEndpoints
{
    public sealed record HealthResponse(string Status, string Database);

    public static RouteGroupBuilder MapHealthEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
                new HealthResponse("ok", await db.Database.CanConnectAsync(ct) ? "ok" : "down"))
            .WithTags("Health")
            .AllowAnonymous();

        return api;
    }
}
