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
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == normalized, ct);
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
            await RecordFailureAsync(user.Id, now, ct);
            return new AuthResult(AuthStatus.InvalidCredentials, user);
        }

        return new AuthResult(AuthStatus.Success, user);
    }

    /// <summary>
    /// Counts in the database, so parallel guesses cannot overwrite each other's count. Also used for directory
    /// accounts, so a wrong organisation password locks the account here in the same way.
    /// </summary>
    public Task RecordFailureAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        DateTimeOffset? lockedUntil = now + LockDuration;
        return db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.LockedUntil, u => u.FailedLoginCount + 1 >= MaxFailedAttempts ? lockedUntil : u.LockedUntil)
                    .SetProperty(u => u.FailedLoginCount, u => u.FailedLoginCount + 1 >= MaxFailedAttempts ? 0 : u.FailedLoginCount + 1)
                    .SetProperty(u => u.UpdatedAt, now),
                ct);
    }
}
