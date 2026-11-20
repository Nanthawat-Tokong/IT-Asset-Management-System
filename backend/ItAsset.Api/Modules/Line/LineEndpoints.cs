using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Line;

public static class LineEndpoints
{
    /// <summary>LINE never sends a webhook body anywhere near this size; anything larger is not from LINE.</summary>
    private const int MaxWebhookBytes = 256 * 1024;

    public static IServiceCollection AddLineModule(this IServiceCollection services)
    {
        services.AddOptions<LineOptions>().BindConfiguration(LineOptions.Section);
        services.AddHttpClient<ILineMessenger, LineMessenger>((sp, client) =>
        {
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<LineOptions>>().Value.ApiBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<LineLinkService>();
        return services;
    }

    public static RouteGroupBuilder MapLineEndpoints(this RouteGroupBuilder api)
    {
        var mine = api.MapGroup("/me/line").WithTags("Me");

        mine.MapGet("/", async (LineLinkService line, CancellationToken ct) => Results.Ok(await line.StatusAsync(ct)));

        mine.MapPost("/link-code", async (LineLinkService line, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return Results.Ok(await line.NewCodeAsync(ct));
        });

        mine.MapDelete("/", async (LineLinkService line, CancellationToken ct) =>
        {
            await line.UnlinkAsync(ct);
            return Results.NoContent();
        });

        // Called by LINE, not by a signed-in user: trusted only when the body carries LINE's signature.
        api.MapPost("/line/webhook", async (HttpRequest request, LineLinkService line, IOptions<LineOptions> options, CancellationToken ct) =>
            {
                if (!options.Value.Enabled)
                {
                    return Results.NotFound();
                }

                if (request.ContentLength > MaxWebhookBytes)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }

                using var reader = new StreamReader(request.Body);
                var body = await reader.ReadToEndAsync(ct);
                if (body.Length > MaxWebhookBytes || !line.IsSignedByLine(body, request.Headers["X-Line-Signature"]))
                {
                    return Results.Unauthorized();
                }

                await line.HandleWebhookAsync(body, ct);
                return Results.Ok();
            })
            .WithTags("Line")
            .AllowAnonymous()
            .DisableAntiforgery();

        return api;
    }
}
