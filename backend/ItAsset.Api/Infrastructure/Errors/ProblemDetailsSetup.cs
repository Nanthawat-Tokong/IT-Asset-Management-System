using ItAsset.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Http;

namespace ItAsset.Api.Infrastructure.Errors;

public static class ProblemDetailsSetup
{
    public const string ErrorsKey = "errors";
    public const string CodeKey = "code";

    /// <summary>Every error response becomes RFC 7807 with a Thai title/detail and the log's traceId.</summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        return services;
    }

    private static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        var status = problem.Status ?? context.HttpContext.Response.StatusCode;

        problem.Status = status;
        problem.Title = ExceptionMapping.TitleFor(status);
        if (string.IsNullOrEmpty(problem.Detail))
        {
            problem.Detail = DefaultDetail(status);
        }

        problem.Extensions["traceId"] = TraceIds.Current(context.HttpContext);
    }

    private static string? DefaultDetail(int status) => status switch
    {
        StatusCodes.Status400BadRequest => Messages.ValidationFailed,
        StatusCodes.Status401Unauthorized => Messages.Unauthenticated,
        StatusCodes.Status403Forbidden => Messages.Forbidden,
        StatusCodes.Status404NotFound => Messages.NotFound,
        StatusCodes.Status429TooManyRequests => Messages.RateLimited,
        >= StatusCodes.Status500InternalServerError => Messages.Internal,
        _ => null,
    };
}
