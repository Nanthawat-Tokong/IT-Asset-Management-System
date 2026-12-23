using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;

namespace ItAsset.Api.Infrastructure.Http;

public static class UploadLimits
{
    /// <summary>Room for the multipart headers and boundaries around one uploaded file.</summary>
    public const long FormOverheadBytes = 64 * 1024;

    /// <summary>
    /// Gives the server an endpoint's own body limit (from [RequestSizeLimit] metadata), so it stops reading an
    /// upload as soon as the body passes it. Minimal API endpoints do not apply that metadata by themselves.
    /// </summary>
    public static IApplicationBuilder UseEndpointRequestSizeLimits(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
            var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (limit is not null && feature is { IsReadOnly: false })
            {
                feature.MaxRequestBodySize = limit.MaxRequestBodySize;
            }

            return next(context);
        });
}
