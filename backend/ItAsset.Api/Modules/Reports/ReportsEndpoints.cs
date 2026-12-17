using ItAsset.Api.Infrastructure.Auth;

namespace ItAsset.Api.Modules.Reports;

public static class ReportsEndpoints
{
    public static IServiceCollection AddReportsModule(this IServiceCollection services)
    {
        services.AddOptions<ReportOptions>().BindConfiguration(ReportOptions.Section);
        services.AddHttpClient(ReportClient.HttpClientName);
        services.AddScoped<IReportClient, ReportClient>();
        services.AddScoped<ReportsService>();
        return services;
    }

    public static RouteGroupBuilder MapReportsEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/reports").WithTags("Reports").RequireAuthorization(Policies.Staff);

        group.MapGet("/", async (ReportsService reports, CancellationToken ct) => Results.Ok(await reports.CatalogAsync(ct)));

        group.MapGet("/{key}", async (string key, string? format, HttpRequest request, ReportsService reports, CancellationToken ct) =>
        {
            var query = request.Query.ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
            var (file, fileName) = await reports.ExportAsync(key, format, query, ct);
            return Results.File(file.Content, file.ContentType, fileName);
        });

        return api;
    }
}
