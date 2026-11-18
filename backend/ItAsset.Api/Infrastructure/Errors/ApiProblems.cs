namespace ItAsset.Api.Infrastructure.Errors;

/// <summary>Error results for endpoints that must keep their response headers (exceptions clear them).</summary>
public static class ApiProblems
{
    public static IResult Unauthorized(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, detail: detail);
}
