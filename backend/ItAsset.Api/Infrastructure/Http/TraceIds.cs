using System.Diagnostics;

namespace ItAsset.Api.Infrastructure.Http;

public static class TraceIds
{
    /// <summary>The id written to both ProblemDetails.traceId and the request log, so users can quote it.</summary>
    public static string Current(HttpContext context) =>
        Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
}
