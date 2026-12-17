using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Auth;

/// <summary>
/// The caller must still be an active, past-forced-change account whose role in the database is one of
/// <see cref="Roles"/>. The role claim in an access token can be up to 15 minutes older than a
/// deactivation or demotion, so it is never trusted alone. This runs before request binding.
/// </summary>
public sealed class CurrentRightsRequirement(params UserRole[] roles) : IAuthorizationRequirement
{
    public IReadOnlyCollection<UserRole> Roles { get; } = roles;
}

public sealed class CurrentRightsHandler(AppDbContext db) : AuthorizationHandler<CurrentRightsRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CurrentRightsRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirst(AuthClaims.Subject)?.Value, out var userId))
        {
            return;
        }

        var cancellation = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        var caller = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.MustChangePassword, u.Role })
            .SingleOrDefaultAsync(cancellation);
        if (caller is { IsActive: true, MustChangePassword: false } && requirement.Roles.Contains(caller.Role))
        {
            context.Succeed(requirement);
        }
    }
}
