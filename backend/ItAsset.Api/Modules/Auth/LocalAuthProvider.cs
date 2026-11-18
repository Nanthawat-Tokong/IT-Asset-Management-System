using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Auth;

public sealed class LocalAuthProvider(AppDbContext db, IPasswordHasher hasher, TimeProvider timeProvider) : IAuthProvider
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    public async Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken ct)
    {
        var normalized = User.NormalizeUsername(username);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Username == normalized, ct);
        if (user is null || !user.IsActive)
        {
            hasher.VerifyAgainstDummy(password);
            return new AuthResult(AuthStatus.InvalidCredentials, user);
        }

        var now = timeProvider.GetUtcNow();
        if (user.LockedUntil > now)
        {
            return new AuthResult(AuthStatus.Locked, user);
        }

        if (!hasher.Verify(password, user.PasswordHash))
        {
            RecordFailure(user, now);
            return new AuthResult(AuthStatus.InvalidCredentials, user);
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        return new AuthResult(AuthStatus.Success, user);
    }

    private static void RecordFailure(User user, DateTimeOffset now)
    {
        user.FailedLoginCount++;
        if (user.FailedLoginCount >= MaxFailedAttempts)
        {
            user.LockedUntil = now + LockDuration;
            user.FailedLoginCount = 0;
        }
    }
}
