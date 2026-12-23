using ItAsset.Api.Modules.Users;

namespace ItAsset.Api.Modules.Auth;

public sealed record LoginRequest(string Username, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <param name="IsDirectoryAccount">Signs in with the organisation's directory (AD/LDAP): its password is changed there, not here.</param>
public sealed record AuthUserDto(Guid Id, string Username, string FullName, UserRole Role, bool MustChangePassword, bool IsDirectoryAccount)
{
    public static AuthUserDto From(User user) =>
        new(user.Id, user.Username, user.FullName, user.Role, user.MustChangePassword, user.AuthProvider != User.LocalProvider);
}

public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, AuthUserDto User);
