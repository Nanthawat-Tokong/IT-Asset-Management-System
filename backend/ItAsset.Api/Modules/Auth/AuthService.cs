using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Auth;

/// <summary>Either a new session, or the message to return with HTTP 401.</summary>
public sealed record AuthOutcome(AuthResponse? Session, string? Error);

public sealed class AuthService(
    AppDbContext db,
    IAuthProvider authProvider,
    IPasswordHasher passwordHasher,
    JwtTokenService tokens,
    IAuditWriter audit,
    IOptions<JwtOptions> jwtOptions,
    IConfiguration configuration,
    TimeProvider timeProvider)
{
    public const string RefreshCookieName = "itasset_rt";
    public const string RefreshCookiePath = "/api/v1/auth";

    private const int RefreshTokenBytes = 32;

    private static readonly AuthOutcome SessionRejected = new(null, Messages.Unauthenticated);

    public async Task<AuthOutcome> LoginAsync(LoginRequest request, HttpResponse response, CancellationToken ct)
    {
        var result = await authProvider.AuthenticateAsync(request.Username, request.Password, ct);
        var userId = result.User?.Id;
        if (result.Status != AuthStatus.Success)
        {
            audit.Add(
                AuditAction.LoginFailed,
                nameof(User),
                userId?.ToString(),
                after: new { username = User.NormalizeUsername(request.Username) },
                userId: userId);
            await db.SaveChangesAsync(ct);
            return new AuthOutcome(null, result.Status == AuthStatus.Locked ? Messages.AccountLocked : Messages.InvalidCredentials);
        }

        audit.Add(AuditAction.LoginSuccess, nameof(User), userId?.ToString(), userId: userId);
        return new AuthOutcome(await IssueSessionAsync(result.User!, response, ct), null);
    }

    public async Task<AuthUserDto> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException();
        return AuthUserDto.From(user);
    }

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
        if (!string.IsNullOrEmpty(token))
        {
            var hash = HashToken(token);
            await RevokeAsync(db.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null), ct);
        }

        ClearCookie(response);
    }

    public async Task<AuthOutcome> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, HttpResponse response, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException();
        if (!user.IsActive)
        {
            // The access token of a deactivated user is still valid for a while; it must not start a new session.
            await RevokeAllAsync(user.Id, ct);
            ClearCookie(response);
            return SessionRejected;
        }

        if (!passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            throw new ValidationFailedException("currentPassword", "รหัสผ่านปัจจุบันไม่ถูกต้อง");
        }

        if (passwordHasher.Verify(request.NewPassword, user.PasswordHash))
        {
            throw new ValidationFailedException("newPassword", "รหัสผ่านใหม่ต้องไม่ซ้ำกับรหัสผ่านเดิม");
        }

        user.PasswordHash = passwordHasher.Hash(request.NewPassword);
        user.MustChangePassword = false;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RevokeAllAsync(user.Id, ct);
        var session = await IssueSessionAsync(user, response, ct);
        await transaction.CommitAsync(ct);
        return new AuthOutcome(session, null);
    }

    /// <summary>Ends every session of the user; each ends at the latest when its access token expires.</summary>
    public Task RevokeAllAsync(Guid userId, CancellationToken ct) =>
        RevokeAsync(db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null), ct);

    /// <summary>Creates an access token and a refresh token, saves pending changes and sets the cookie.</summary>
    public async Task<AuthResponse> IssueSessionAsync(User user, HttpResponse response, CancellationToken ct)
    {
        var (token, plainText) = NewRefreshToken(user);
        return await SaveSessionAsync(user, token, plainText, response, ct);
    }

    private async Task<AuthOutcome> RotateAsync(string? token, HttpResponse response, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
        {
            return SessionRejected;
        }

        var hash = HashToken(token);
        var stored = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null)
        {
            return SessionRejected;
        }

        if (stored.RevokedAt is not null)
        {
            // Only a token already exchanged for a new one proves a copy exists. One ended by logout
            // or a password change just stops working, so the user's current sessions stay.
            if (stored.ReplacedById is not null)
            {
                await RevokeAllAsync(stored.UserId, ct);
            }

            return SessionRejected;
        }

        var now = timeProvider.GetUtcNow();
        if (stored.ExpiresAt <= now)
        {
            return SessionRejected;
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == stored.UserId, ct);
        if (user is not { IsActive: true })
        {
            await RevokeAllAsync(stored.UserId, ct);
            return SessionRejected;
        }

        var (replacement, plainText) = NewRefreshToken(user);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The condition makes this atomic: of two parallel requests with one token, only one can win.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.RevokedAt, now)
                    .SetProperty(t => t.ReplacedById, replacement.Id)
                    .SetProperty(t => t.UpdatedAt, now),
                ct);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(ct);
            await RevokeAllAsync(stored.UserId, ct);
            return SessionRejected;
        }

        var session = await SaveSessionAsync(user, replacement, plainText, response, ct);
        await transaction.CommitAsync(ct);
        return new AuthOutcome(session, null);
    }

    private (RefreshToken Token, string PlainText) NewRefreshToken(User user)
    {
        var plainText = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RefreshTokenBytes));
        var token = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(plainText),
            ExpiresAt = timeProvider.GetUtcNow().AddDays(jwtOptions.Value.RefreshTokenDays),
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
