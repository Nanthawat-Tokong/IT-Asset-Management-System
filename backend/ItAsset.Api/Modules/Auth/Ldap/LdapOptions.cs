using ItAsset.Api.Modules.Users;

namespace ItAsset.Api.Modules.Auth.Ldap;

/// <summary>Sign-in with the organisation directory. Off unless <see cref="Enabled"/>; local accounts always keep working.</summary>
public sealed class LdapOptions
{
    public const string Section = "Ldap";

    public bool Enabled { get; set; }

    public string Host { get; set; } = "";

    /// <summary>389 for LDAP (with <see cref="StartTls"/>), 636 for LDAPS (<see cref="UseSsl"/>).</summary>
    public int Port { get; set; } = 389;

    public bool UseSsl { get; set; }

    public bool StartTls { get; set; }

    /// <summary>
    /// How a user name becomes the name to bind with: <c>{0}@corp.example.go.th</c> for Active Directory, or
    /// <c>uid={0},ou=people,dc=example,dc=go,dc=th</c> for OpenLDAP.
    /// </summary>
    public string UserDnTemplate { get; set; } = "";

    /// <summary>
    /// Active Directory only: where the signed-in account (by the sAMAccountName the server reports) is found, for
    /// the name, e-mail and memberOf. Servers that report a DN, such as OpenLDAP, read that entry directly.
    /// </summary>
    public string SearchBase { get; set; } = "";

    public string DisplayNameAttribute { get; set; } = "displayName";

    public string EmailAttribute { get; set; } = "mail";

    /// <summary>Optional: also look for groups here that list the user as <c>member</c> (servers without memberOf).</summary>
    public string? GroupSearchBase { get; set; }

    /// <summary>Group names (CN) or full DNs whose members are administrators.</summary>
    public string[] AdminGroups { get; set; } = [];

    /// <summary>Group names (CN) or full DNs whose members are staff.</summary>
    public string[] StaffGroups { get; set; } = [];

    /// <summary>Role for everyone else. With no group lists set, an administrator can change roles in the app.</summary>
    public UserRole DefaultRole { get; set; } = UserRole.User;

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Longest a directory account stays signed in, however often it refreshes. Signing in again checks the password
    /// and groups against the directory, so a disabled account or a removed group takes effect within this time.
    /// </summary>
    public int SessionHours { get; set; } = 12;

    public const int MaxSessionHours = 24 * 30;

    /// <summary>Blank entries (what docker compose passes for an empty variable) do not count as a mapping.</summary>
    public IEnumerable<string> AdminGroupNames => AdminGroups.Where(g => !string.IsNullOrWhiteSpace(g));

    public IEnumerable<string> StaffGroupNames => StaffGroups.Where(g => !string.IsNullOrWhiteSpace(g));

    public bool MapsGroups => AdminGroupNames.Any() || StaffGroupNames.Any();
}

/// <summary>Who the directory says the person is. <see cref="Groups"/> are full DNs.</summary>
public sealed record LdapIdentity(string DistinguishedName, string? FullName, string? Email, IReadOnlyList<string> Groups);

/// <summary>The directory could not be reached or answered with an error other than wrong credentials.</summary>
public sealed class DirectoryUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface ILdapDirectory
{
    /// <summary>The person when the password is right; null for a wrong password or an unknown user.</summary>
    Task<LdapIdentity?> AuthenticateAsync(string username, string password, CancellationToken ct);
}
