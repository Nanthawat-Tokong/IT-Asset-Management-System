using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Reports;

public sealed class ReportOptions
{
    public const string Section = "ReportService";

    public string BaseUrl { get; set; } = "http://report-service:8080";

    /// <summary>Shared secret with report-service. Empty = reports are unavailable (503).</summary>
    public string Token { get; set; } = "";

    /// <summary>Host used inside QR codes on labels, e.g. https://assets.example.org.</summary>
    public string QrBaseUrl { get; set; } = "https://localhost";

    public int TimeoutSeconds { get; set; } = 30;
}

public sealed record RenderedReport(byte[] Content, string ContentType);

public interface IReportClient
{
    Task<RenderedReport> RenderAsync(string report, string format, IReadOnlyDictionary<string, string> parameters, CancellationToken ct);
}

public sealed class ReportClient(IHttpClientFactory factory, IOptions<ReportOptions> options, ILogger<ReportClient> logger) : IReportClient
{
    public const string HttpClientName = "report-service";

    public async Task<RenderedReport> RenderAsync(string report, string format, IReadOnlyDictionary<string, string> parameters, CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.Token))
        {
            logger.LogError("ReportService:Token is not configured");
            throw new ServiceUnavailableException(Messages.ReportServiceUnavailable);
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(o.TimeoutSeconds));
            var client = factory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(o.BaseUrl), "/render"))
            {
                Content = JsonContent.Create(new { report, format, @params = parameters }),
            };
            request.Headers.Add("X-Report-Token", o.Token);
            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("report-service answered {Status} for {Report}", (int)response.StatusCode, report);
                throw new ServiceUnavailableException(Messages.ReportServiceUnavailable);
            }

            return new RenderedReport(
                await response.Content.ReadAsByteArrayAsync(timeout.Token),
                response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "report-service is not reachable or too slow for {Report}", report);
            throw new ServiceUnavailableException(Messages.ReportServiceUnavailable);
        }
    }
}
