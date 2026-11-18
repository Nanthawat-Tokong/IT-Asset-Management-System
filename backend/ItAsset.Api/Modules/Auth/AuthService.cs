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
    JwtTokenService tokens,
    IAuditWriter audit,
    IOptions<JwtOptions> jwtOptions,
    IConfiguration configuration,
    TimeProvider timeProvider)
{
    public const string RefreshCookieName = "itasset_rt";
    public const string RefreshCookiePath = "/api/v1/auth";

    private const int RefreshTokenBytes = 32;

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

    /// <summary>Creates an access token and a refresh token, saves pending changes and sets the cookie.</summary>
    public async Task<AuthResponse> IssueSessionAsync(User user, HttpResponse response, CancellationToken ct)
    {
        var (session, _) = await CreateSessionAsync(user, response, ct);
        return session;
    }

    private async Task<(AuthResponse Session, RefreshToken Stored)> CreateSessionAsync(User user, HttpResponse response, CancellationToken ct)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RefreshTokenBytes));
        var expiresAt = timeProvider.GetUtcNow().AddDays(jwtOptions.Value.RefreshTokenDays);
        var stored = new RefreshToken { UserId = user.Id, TokenHash = HashToken(token), ExpiresAt = expiresAt };
        db.RefreshTokens.Add(stored);
        await db.SaveChangesAsync(ct);

        response.Cookies.Append(RefreshCookieName, token, CookieOptions(expiresAt));
        var access = tokens.CreateAccessToken(user);
        return (new AuthResponse(access.Token, access.ExpiresAt, AuthUserDto.From(user)), stored);
    }

    private CookieOptions CookieOptions(DateTimeOffset expiresAt) => new()
    {
        HttpOnly = true,
        Secure = configuration.GetValue("Auth:RefreshCookieSecure", true),
        SameSite = SameSiteMode.Strict,
        Path = RefreshCookiePath,
        Expires = expiresAt,
    };

    private static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
