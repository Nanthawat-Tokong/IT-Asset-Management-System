using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Reports;

public sealed record ReportCatalogItem(string Key, string Title, bool PdfOnly);

public sealed class ReportsService(StaffGuard guard, IReportClient client, IAuditWriter audit, AppDbContext db, IOptions<ReportOptions> options)
{
    public async Task<IReadOnlyList<ReportCatalogItem>> CatalogAsync(CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return ReportDefinitions.All.Select(r => new ReportCatalogItem(r.Key, r.Title, r.PdfOnly)).ToList();
    }

    public async Task<(RenderedReport File, string FileName)> ExportAsync(
        string key, string? format, IReadOnlyDictionary<string, string?> query, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var report = ReportDefinitions.Find(key) ?? throw new NotFoundException();
        var normalisedFormat = (format ?? "pdf").ToLowerInvariant();
        if (normalisedFormat is not ("pdf" or "xlsx") || (report.PdfOnly && normalisedFormat != "pdf"))
        {
            throw new ValidationFailedException("format", Messages.ReportFormatInvalid);
        }

        var parameters = ReportDefinitions.Validate(report, query);
        if (report.Key is "qr-labels" or "qr-label-roll")
        {
            parameters["baseUrl"] = options.Value.QrBaseUrl.TrimEnd('/');
        }

        var file = await client.RenderAsync(report.Key, normalisedFormat, parameters, ct);
        // Only what the person asked for is recorded (the QR base address is server configuration).
        audit.Add(AuditAction.Export, "Report", report.Key, after: new { format = normalisedFormat, parameters = query.Where(q => !string.IsNullOrEmpty(q.Value) && report.Params.Any(p => p.Name == q.Key)).ToDictionary(q => q.Key, q => q.Value) });
        await db.SaveChangesAsync(ct);
        return (file, $"{report.Key}.{normalisedFormat}");
    }
}
