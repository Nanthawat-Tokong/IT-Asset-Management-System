using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;

namespace ItAsset.Api.Modules.Users;

public static class UsersEndpoints
{
    public static IServiceCollection AddUsersModule(this IServiceCollection services)
    {
        services.AddScoped<UsersService>();
        return services;
    }

    public static RouteGroupBuilder MapUsersEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/users/lookup", async (string? q, UsersService users, CancellationToken ct) =>
                Results.Ok(await users.LookupAsync(q, ct)))
            .WithTags("Users")
            .RequireAuthorization(Policies.Staff);

        var admin = api.MapGroup("/users").WithTags("Users").RequireAuthorization(Policies.Admin);

        admin.MapGet("/", async (
                [AsParameters] UserListQuery filter,
                [AsParameters] PageQuery page,
                UsersService users,
                CancellationToken ct) =>
            Results.Ok(await users.ListAsync(filter, page, ct)));

        admin.MapGet("/{id:guid}", async (Guid id, UsersService users, CancellationToken ct) =>
            Results.Ok(await users.GetAsync(id, ct)));

        admin.MapPost("/", async (CreateUserRequest request, UsersService users, CancellationToken ct) =>
            {
                var created = await users.CreateAsync(request, ct);
                return Results.Created($"/api/v1/users/{created.Id}", created);
            })
            .WithValidation<CreateUserRequest>();

        admin.MapPut("/{id:guid}", async (Guid id, UpdateUserRequest request, UsersService users, CancellationToken ct) =>
                Results.Ok(await users.UpdateAsync(id, request, ct)))
            .WithValidation<UpdateUserRequest>();

        admin.MapPost("/{id:guid}/reset-password", async (Guid id, ResetPasswordRequest request, UsersService users, CancellationToken ct) =>
            {
                await users.ResetPasswordAsync(id, request, ct);
                return Results.NoContent();
            })
            .WithValidation<ResetPasswordRequest>();

        return api;
    }
}
