using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Auth.Ldap;

namespace ItAsset.Api.Modules.Auth;

public static class AuthEndpoints
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        services.AddOptions<LdapOptions>()
            .BindConfiguration(LdapOptions.Section)
            .Validate(
                o => o.SessionHours is >= 1 and <= LdapOptions.MaxSessionHours,
                $"Ldap:SessionHours must be between 1 and {LdapOptions.MaxSessionHours}.")
            .ValidateOnStart();
        services.AddSingleton<ILdapDirectory, NovellLdapDirectory>();
        services.AddScoped<LocalAuthProvider>();
        // Local accounts as before; with Ldap:Enabled, every other name is checked against the directory.
        services.AddScoped<IAuthProvider, DirectoryAuthProvider>();
        services.AddScoped<AuthService>();
        return services;
    }

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, AuthService auth, HttpResponse response, CancellationToken ct) =>
                ToResult(await auth.LoginAsync(request, response, ct)))
            .WithValidation<LoginRequest>()
            .RequireRateLimiting(RateLimiting.LoginPolicy)
            .AllowAnonymous();

        group.MapPost("/refresh", async (HttpContext context, AuthService auth, CancellationToken ct) =>
                ToResult(await auth.RefreshAsync(RefreshCookie(context), context.Response, ct)))
            .AllowAnonymous();

        group.MapPost("/logout", async (HttpContext context, AuthService auth, CancellationToken ct) =>
            {
                await auth.LogoutAsync(RefreshCookie(context), context.Response, ct);
                return Results.NoContent();
            })
            .AllowAnonymous();

        group.MapPost("/change-password", async (
                ChangePasswordRequest request,
                ICurrentUser currentUser,
                AuthService auth,
                HttpResponse response,
                CancellationToken ct) =>
                ToResult(await auth.ChangePasswordAsync(RequireUserId(currentUser), request, response, ct)))
            .WithValidation<ChangePasswordRequest>();

        group.MapGet("/me", async (ICurrentUser currentUser, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.GetUserAsync(RequireUserId(currentUser), ct)));

        group.MapGet("/account", async (ICurrentUser currentUser, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.GetAccountAsync(RequireUserId(currentUser), ct)));

        return api;
    }

    private static string? RefreshCookie(HttpContext context) => context.Request.Cookies[AuthService.RefreshCookieName];

    private static Guid RequireUserId(ICurrentUser currentUser) => currentUser.UserId ?? throw new NotFoundException();

    private static IResult ToResult(AuthOutcome outcome) =>
        outcome.Session is { } session ? Results.Ok(session) : ApiProblems.Unauthorized(outcome.Error!);
}
