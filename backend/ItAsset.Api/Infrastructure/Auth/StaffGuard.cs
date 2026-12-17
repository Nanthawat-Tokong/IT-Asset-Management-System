using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Auth;

/// <summary>
/// Confirms from the database that the caller is still an active, signed-in-ready ADMIN or STAFF.
/// An access token can be older than a deactivation, a demotion or a password reset, so a sensitive
/// action must not trust the role claim alone.
/// </summary>
public sealed class StaffGuard(AppDbContext db, ICurrentUser currentUser)
{
    public async Task<User> RequireAsync(CancellationToken ct)
    {
        var caller = await RequireActiveUserAsync(ct);
        return caller.Role is UserRole.Admin or UserRole.Staff ? caller : throw new ForbiddenException();
    }

    /// <summary>Any role, but the account must still be active and past the forced password change.</summary>
    public async Task<User> RequireActiveUserAsync(CancellationToken ct)
    {
        var callerId = currentUser.UserId ?? throw new ForbiddenException();
        var caller = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == callerId, ct);
        if (caller is not { IsActive: true, MustChangePassword: false })
        {
            throw new ForbiddenException();
        }

        return caller;
    }
}
