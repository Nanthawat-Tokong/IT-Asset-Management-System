using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Auth;

public static class AuthEndpoints
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        services.AddScoped<IAuthProvider, LocalAuthProvider>();
        services.AddScoped<AuthService>();
        return services;
    }

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, AuthService auth, HttpResponse response, CancellationToken ct) =>
                ToResult(await auth.LoginAsync(request, response, ct)))
            .WithValidation<LoginRequest>()
            .AllowAnonymous();

        group.MapGet("/me", async (ICurrentUser currentUser, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.GetUserAsync(currentUser.UserId ?? throw new NotFoundException(), ct)));

        return api;
    }

    private static IResult ToResult(AuthOutcome outcome) =>
        outcome.Session is { } session ? Results.Ok(session) : ApiProblems.Unauthorized(outcome.Error!);
}
