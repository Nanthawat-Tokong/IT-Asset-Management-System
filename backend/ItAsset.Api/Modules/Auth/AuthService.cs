using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Auth.Ldap;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Auth;

/// <summary>Either a new session, or the message to return with HTTP 401.</summary>
public sealed record AuthOutcome(AuthResponse? Session, string? Error);

/// <summary>Every change to a session runs under the user lock, see <see cref="UserLocks"/>.</summary>
public sealed class AuthService(
    AppDbContext db,
    IAuthProvider authProvider,
    LocalAuthProvider localAuth,
    IPasswordHasher passwordHasher,
    JwtTokenService tokens,
    IAuditWriter audit,
    IOptions<JwtOptions> jwtOptions,
    IOptions<LdapOptions> ldapOptions,
    IConfiguration configuration,
    TimeProvider timeProvider)
{
    public const string RefreshCookieName = "itasset_rt";
    public const string RefreshCookiePath = "/api/v1/auth";

    private const int RefreshTokenBytes = 32;
    private const string WrongCurrentPassword = "รหัสผ่านปัจจุบันไม่ถูกต้อง";

    private static readonly AuthOutcome SessionRejected = new(null, Messages.Unauthenticated);

    public async Task<AuthOutcome> LoginAsync(LoginRequest request, HttpResponse response, CancellationToken ct)
    {
        var result = await authProvider.AuthenticateAsync(request.Username, request.Password, ct);
        if (result.Status != AuthStatus.Success)
        {
            return await RejectLoginAsync(request, result, ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(result.User!.Id, ct);

        // The password was checked before the lock, so the account may have changed since.
        if (user is not { IsActive: true }
            || user.PasswordHash != result.User.PasswordHash
            || user.LockedUntil > timeProvider.GetUtcNow())
        {
            await transaction.RollbackAsync(ct);
            return await RejectLoginAsync(request, new AuthResult(AuthStatus.InvalidCredentials, result.User), ct);
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        audit.Add(AuditAction.LoginSuccess, nameof(User), user.Id.ToString(), userId: user.Id);
        var session = await IssueSessionAsync(user, response, ct);
        await transaction.CommitAsync(ct);
        return new AuthOutcome(session, null);
    }

    public async Task<AuthUserDto> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException();
        return AuthUserDto.From(user);
    }

    public async Task<AccountDto> GetAccountAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new AccountDto(
                u.Username,
                u.FullName,
                u.Role,
                u.Department == null ? null : u.Department.Name,
                u.Email,
                u.AuthProvider != User.LocalProvider))
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();

    /// <summary>Exchanges a refresh token for a new session. Any failure also clears the cookie.</summary>
    public async Task<AuthOutcome> RefreshAsync(string? token, HttpResponse response, CancellationToken ct)
    {
        var outcome = await RotateAsync(token, response, ct);
        if (outcome.Session is null)
        {
            ClearCookie(response);
        }

        return outcome;
    }

    public async Task LogoutAsync(string? token, HttpResponse response, CancellationToken ct)
    {
        if (await FindOwnerAsync(token, ct) is { } userId)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.LockUserAsync(userId, ct);

            // A refresh that finished first moved this session to a newer token, so the newest one ends here.
            var hash = HashToken(token!);
            var current = await db.RefreshTokens.SingleAsync(t => t.TokenHash == hash, ct);
            while (current.ReplacedById is { } nextId)
            {
                current = await db.RefreshTokens.SingleAsync(t => t.Id == nextId, ct);
            }

            await RevokeAsync(db.RefreshTokens.Where(t => t.Id == current.Id && t.RevokedAt == null), ct);
            await transaction.CommitAsync(ct);
        }

        ClearCookie(response);
    }

    public async Task<AuthOutcome> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, HttpResponse response, CancellationToken ct)
    {
        var snapshot = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException();
        if (snapshot.AuthProvider != User.LocalProvider)
        {
            throw new DomainException(Messages.DirectoryPasswordElsewhere);
        }

        // A wrong current password counts like a failed sign-in, so a borrowed session cannot guess it without end.
        // When the account locks, every session ends: the guesser is signed out too.
        if (snapshot.IsActive && snapshot.LockedUntil > timeProvider.GetUtcNow())
        {
            return await EndSessionsOfLockedAccountAsync(userId, response, ct);
        }

        string? newHash = null;
        if (snapshot.IsActive)
        {
            if (!passwordHasher.Verify(request.CurrentPassword, snapshot.PasswordHash))
            {
                await localAuth.RecordFailureAsync(userId, timeProvider.GetUtcNow(), ct);
                var lockedUntil = await db.Users.Where(u => u.Id == userId).Select(u => u.LockedUntil).SingleAsync(ct);
                if (lockedUntil > timeProvider.GetUtcNow())
                {
                    return await EndSessionsOfLockedAccountAsync(userId, response, ct);
                }

                throw new ValidationFailedException("currentPassword", WrongCurrentPassword);
            }

            if (passwordHasher.Verify(request.NewPassword, snapshot.PasswordHash))
            {
                throw new ValidationFailedException("newPassword", "รหัสผ่านใหม่ต้องไม่ซ้ำกับรหัสผ่านเดิม");
            }

            newHash = passwordHasher.Hash(request.NewPassword);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct) ?? throw new NotFoundException();
        if (!user.IsActive || newHash is null)
        {
            // The access token of a deactivated user is still valid for a while; it must not start a new session.
            await RevokeAllAsync(user.Id, ct);
            await transaction.CommitAsync(ct);
            ClearCookie(response);
            return SessionRejected;
        }

        // A password set while this request was hashing must not be overwritten.
        if (user.PasswordHash != snapshot.PasswordHash)
        {
            throw new ValidationFailedException("currentPassword", WrongCurrentPassword);
        }

        user.PasswordHash = newHash;
        user.MustChangePassword = false;
        await RevokeAllAsync(user.Id, ct);
        var session = await IssueSessionAsync(user, response, ct);
        await transaction.CommitAsync(ct);
        return new AuthOutcome(session, null);
    }

    private async Task<AuthOutcome> EndSessionsOfLockedAccountAsync(Guid userId, HttpResponse response, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct) ?? throw new NotFoundException();
        await RevokeAllAsync(user.Id, ct);
        await transaction.CommitAsync(ct);
        ClearCookie(response);
        return new AuthOutcome(null, Messages.AccountLocked);
    }

    /// <summary>
    /// Ends every session of the user; each ends at the latest when its access token expires.
    /// Call it inside the transaction that holds the user lock.
    /// </summary>
    public Task RevokeAllAsync(Guid userId, CancellationToken ct) =>
        RevokeAsync(db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null), ct);

    private async Task<AuthOutcome> RejectLoginAsync(LoginRequest request, AuthResult result, CancellationToken ct)
    {
        var userId = result.User?.Id;
        audit.Add(
            AuditAction.LoginFailed,
            nameof(User),
            userId?.ToString(),
            after: new { username = User.NormalizeUsername(request.Username) },
            userId: userId);
        await db.SaveChangesAsync(ct);
        return new AuthOutcome(null, result.Status == AuthStatus.Locked ? Messages.AccountLocked : Messages.InvalidCredentials);
    }

    private async Task<AuthOutcome> RotateAsync(string? token, HttpResponse response, CancellationToken ct)
    {
        if (await FindOwnerAsync(token, ct) is not { } userId)
        {
            return SessionRejected;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.LockUserAsync(userId, ct);
        var hash = HashToken(token!);
        var stored = await db.RefreshTokens.SingleAsync(t => t.TokenHash == hash, ct);

        if (stored.RevokedAt is not null)
        {
            // Only a token already exchanged for a new one proves a copy exists. One ended by logout
            // or a password change just stops working, so the user's current sessions stay.
            if (stored.ReplacedById is not null)
            {
                await RevokeAllAsync(userId, ct);
                await transaction.CommitAsync(ct);
            }

            return SessionRejected;
        }

        var now = timeProvider.GetUtcNow();
        if (stored.ExpiresAt <= now)
        {
            return SessionRejected;
        }

        if (user is not { IsActive: true })
        {
            await RevokeAllAsync(userId, ct);
            await transaction.CommitAsync(ct);
            return SessionRejected;
        }

        // A directory account must sign in again every few hours, so the directory decides again whether it may
        // still use the app and with which role. Local accounts keep the sliding refresh.
        var sessionStartedAt = stored.SessionStartedAt ?? stored.CreatedAt;
        if (user.AuthProvider != User.LocalProvider && sessionStartedAt.AddHours(ldapOptions.Value.SessionHours) <= now)
        {
            stored.RevokedAt = now;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return SessionRejected;
        }

        var (replacement, plainText) = NewRefreshToken(user, sessionStartedAt);
        stored.RevokedAt = now;
        stored.ReplacedById = replacement.Id;
        var session = await SaveSessionAsync(user, replacement, plainText, response, ct);
        await transaction.CommitAsync(ct);
        return new AuthOutcome(session, null);
    }

    private async Task<Guid?> FindOwnerAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        var hash = HashToken(token);
        return await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.UserId)
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>Creates an access token and a refresh token, saves pending changes and sets the cookie.</summary>
    private Task<AuthResponse> IssueSessionAsync(User user, HttpResponse response, CancellationToken ct)
    {
        var (token, plainText) = NewRefreshToken(user);
        return SaveSessionAsync(user, token, plainText, response, ct);
    }

    private (RefreshToken Token, string PlainText) NewRefreshToken(User user, DateTimeOffset? sessionStartedAt = null)
    {
        var plainText = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RefreshTokenBytes));
        var token = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(plainText),
            ExpiresAt = timeProvider.GetUtcNow().AddDays(jwtOptions.Value.RefreshTokenDays),
            SessionStartedAt = sessionStartedAt ?? timeProvider.GetUtcNow(),
        };
        return (token, plainText);
    }

    private async Task<AuthResponse> SaveSessionAsync(User user, RefreshToken token, string plainText, HttpResponse response, CancellationToken ct)
    {
        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(ct);

        var cookie = CookieOptions();
        cookie.Expires = token.ExpiresAt;
        response.Cookies.Append(RefreshCookieName, plainText, cookie);

        var access = tokens.CreateAccessToken(user);
        return new AuthResponse(access.Token, access.ExpiresAt, AuthUserDto.From(user));
    }

    private Task RevokeAsync(IQueryable<RefreshToken> query, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        return query.ExecuteUpdateAsync(
            setters => setters
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.UpdatedAt, now),
            ct);
    }

    private void ClearCookie(HttpResponse response) => response.Cookies.Delete(RefreshCookieName, CookieOptions());

    private CookieOptions CookieOptions() => new()
    {
        HttpOnly = true,
        Secure = configuration.GetValue("Auth:RefreshCookieSecure", true),
        SameSite = SameSiteMode.Strict,
        Path = RefreshCookiePath,
    };

    private static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
