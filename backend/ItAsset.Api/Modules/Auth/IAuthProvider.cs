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

/// <summary>
/// The extension point for other sign-in sources (LDAP/SSO). The returned user is only a snapshot:
/// the caller confirms it under the user lock before starting a session.
/// </summary>
public interface IAuthProvider
{
    Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken ct);
}
