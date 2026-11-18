using System.Globalization;
using ItAsset.Api.Infrastructure.Http;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.Grafana.Loki;

namespace ItAsset.Api.Infrastructure.Logging;

public static class LoggingSetup
{
    private const string RequestTemplate = "HTTP {method} {path} responded {statusCode} in {elapsedMs:0.0} ms";

    /// <summary>Logger per host (no static Log.Logger), so several test hosts can run side by side.</summary>
    public static IServiceCollection AddApiLogging(this IServiceCollection services) =>
        services.AddSerilog((provider, logger) =>
        {
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var lokiUrl = provider.GetRequiredService<IConfiguration>()["Logging:LokiUrl"];

            logger.MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture);

            if (!string.IsNullOrWhiteSpace(lokiUrl))
            {
                logger.WriteTo.GrafanaLoki(
                    lokiUrl,
                    labels:
                    [
                        new LokiLabel { Key = "app", Value = "itasset-api" },
                        new LokiLabel { Key = "env", Value = environment.EnvironmentName },
                    ],
                    propertiesAsLabels: ["level"]);
            }
        });

    /// <summary>One line per request. Only the path is logged: never the query string, headers or body.</summary>
    public static IApplicationBuilder UseApiRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = RequestTemplate;
            options.GetMessageTemplateProperties = (context, path, elapsedMs, statusCode) =>
            [
                new LogEventProperty("method", new ScalarValue(context.Request.Method)),
                new LogEventProperty("path", new ScalarValue(path)),
                new LogEventProperty("statusCode", new ScalarValue(statusCode)),
                new LogEventProperty("elapsedMs", new ScalarValue(elapsedMs)),
            ];
            options.EnrichDiagnosticContext = (diagnostics, context) =>
            {
                diagnostics.Set("traceId", TraceIds.Current(context));
                diagnostics.Set("userId", context.User.FindFirst("sub")?.Value);
            };
        });
}
