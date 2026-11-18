using ItAsset.Api.Infrastructure.Errors;
using Microsoft.AspNetCore.Mvc;

namespace ItAsset.Api.Infrastructure.Auth;

/// <summary>A user who must change their password can reach only the /auth endpoints.</summary>
public sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    public const string ErrorCode = "PASSWORD_CHANGE_REQUIRED";

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetails)
    {
        var path = context.Request.Path;
        var mustChange = context.User.FindFirst(AuthClaims.PasswordChange)?.Value == "true";
        if (!mustChange || !path.StartsWithSegments("/api/v1") || path.StartsWithSegments("/api/v1/auth"))
        {
            await next(context);
            return;
        }

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Detail = Messages.PasswordChangeRequired,
        };
        problem.Extensions[ProblemDetailsSetup.CodeKey] = ErrorCode;

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await problemDetails.WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }
}
