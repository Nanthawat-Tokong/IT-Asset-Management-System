namespace ItAsset.Api.Infrastructure.Auth;

public static class Policies
{
    /// <summary>ADMIN only.</summary>
    public const string Admin = "Admin";

    /// <summary>ADMIN or STAFF.</summary>
    public const string Staff = "Staff";
}

public static class AuthClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Role = "role";
    public const string FullName = "full_name";
    public const string PasswordChange = "pwd_change";
}
