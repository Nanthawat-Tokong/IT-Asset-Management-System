using ItAsset.Api.Modules.Users;

namespace ItAsset.Api.Modules.Auth;

public enum AuthStatus
{
    Success,
    InvalidCredentials,
    Locked,
}

/// <summary><see cref="User"/> is set whenever the account is known, so failures can be audited against it.</summary>
public sealed record AuthResult(AuthStatus Status, User? User);

/// <summary>The extension point for other sign-in sources (LDAP/SSO). Changes to the user are saved by the caller.</summary>
public interface IAuthProvider
{
    Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken ct);
}
