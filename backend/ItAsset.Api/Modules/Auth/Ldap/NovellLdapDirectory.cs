using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Novell.Directory.Ldap;

namespace ItAsset.Api.Modules.Auth.Ldap;

/// <summary>
/// Checks a password by binding to the directory as that person, then reads their name, e-mail and groups with the
/// same connection. No service account or stored directory password is needed.
/// </summary>
public sealed partial class NovellLdapDirectory(IOptions<LdapOptions> options, ILogger<NovellLdapDirectory> logger) : ILdapDirectory
{
    public async Task<LdapIdentity?> AuthenticateAsync(string username, string password, CancellationToken ct)
    {
        // An empty password would be an "unauthenticated bind", which many servers accept as a success.
        // Names are limited to plain account characters, so nothing typed can change a DN or a search filter.
        if (string.IsNullOrEmpty(password) || !AccountName().IsMatch(username))
        {
            return null;
        }

        var o = options.Value;
        var connectionOptions = new LdapConnectionOptions();
        if (o.UseSsl)
        {
            connectionOptions.UseSsl();
        }

        using var connection = new LdapConnection(connectionOptions) { ConnectionTimeout = o.TimeoutSeconds * 1000 };
        try
        {
            await connection.ConnectAsync(o.Host, o.Port, ct);
            if (o.StartTls)
            {
                await connection.StartTlsAsync(ct);
            }
        }
        catch (Exception ex) when (ex is LdapException or SocketException or IOException or TimeoutException)
        {
            throw new DirectoryUnavailableException("ระบบบัญชีขององค์กรไม่ตอบสนอง กรุณาลองใหม่ภายหลัง", ex);
        }

        var bindName = string.Format(o.UserDnTemplate, username);
        try
        {
            await connection.BindAsync(bindName, password, ct);
        }
        catch (LdapException ex) when (ex.ResultCode == LdapException.InvalidCredentials)
        {
            return null;
        }
        catch (LdapException ex)
        {
            throw new DirectoryUnavailableException("ระบบบัญชีขององค์กรไม่ตอบสนอง กรุณาลองใหม่ภายหลัง", ex);
        }

        // The password was right. Whatever details the directory lets this person read are taken; a detail that
        // cannot be read never turns a correct password into a failed sign-in.
        return await ReadIdentityAsync(connection, o, username, bindName, ct);
    }

    private async Task<LdapIdentity> ReadIdentityAsync(LdapConnection connection, LdapOptions o, string username, string bindName, CancellationToken ct)
    {
        string[] attributes = [o.DisplayNameAttribute, "cn", o.EmailAttribute, "memberOf"];
        var entry = await ReadOwnEntryAsync(connection, o, username, bindName, attributes, ct);
        var dn = entry?.Dn ?? bindName;
        var set = entry?.GetAttributeSet();
        var groups = new List<string>();
        if (set is not null && set.TryGetValue("memberOf", out var memberOf))
        {
            groups.AddRange(memberOf.StringValueArray);
        }

        if (!string.IsNullOrWhiteSpace(o.GroupSearchBase))
        {
            var filter = $"(|(member={EscapeFilter(dn)})(uniqueMember={EscapeFilter(dn)}))";
            var found = await TryAsync<List<string>>(async () =>
            {
                var names = new List<string>();
                var results = await connection.SearchAsync(o.GroupSearchBase, LdapConnection.ScopeSub, filter, ["cn"], false, ct);
                while (await results.HasMoreAsync(ct))
                {
                    names.Add((await results.NextAsync(ct)).Dn);
                }

                return names;
            }, username, "groups");
            groups.AddRange(found ?? []);
        }

        return new LdapIdentity(
            dn,
            set is null ? null : Value(set, o.DisplayNameAttribute) ?? Value(set, "cn"),
            set is null ? null : Value(set, o.EmailAttribute),
            groups.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>
    /// The entry of the person who just signed in, and nobody else's: the name, e-mail and groups (and so the role)
    /// come from it. Searching by the typed name could find another person with the same name elsewhere in the
    /// directory, and in Active Directory name@domain can sign in an account whose own name is different, so the
    /// server is asked who signed in instead.
    /// </summary>
    private async Task<LdapEntry?> ReadOwnEntryAsync(LdapConnection connection, LdapOptions o, string username, string bindName, string[] attributes, CancellationToken ct)
    {
        var authzId = await TryAsync<string>(async () => (await connection.WhoAmIAsync(ct)).AuthzId, username, "identity");
        var (dn, accountName) = SignedInAs(authzId, bindName);
        if (dn is not null)
        {
            // Reading one's own entry is allowed even by directories that let nobody search.
            return await TryAsync<LdapEntry>(async () => await connection.ReadAsync(dn, attributes, ct), username, "own entry");
        }

        if (accountName is null || string.IsNullOrWhiteSpace(o.SearchBase))
        {
            logger.LogWarning("Signed in {Username} but could not tell which directory entry is theirs; name, e-mail and groups are not read", username);
            return null;
        }

        var found = await TryAsync<List<LdapEntry>>(async () =>
        {
            var entries = new List<LdapEntry>();
            var filter = $"(sAMAccountName={EscapeFilter(accountName)})";
            var results = await connection.SearchAsync(o.SearchBase, LdapConnection.ScopeSub, filter, attributes, false, ct);
            // Two are enough to know the name does not point at one account.
            while (entries.Count < 2 && await results.HasMoreAsync(ct))
            {
                try
                {
                    entries.Add(await results.NextAsync(ct));
                }
                catch (LdapReferralException)
                {
                    // A pointer to another naming context (Active Directory's DNS zones), not a person.
                }
            }

            return entries;
        }, username, "entry search");

        if (found is { Count: > 1 })
        {
            logger.LogWarning("More than one account under {SearchBase} is called {AccountName}; name, e-mail and groups are not read. Narrow Ldap:SearchBase to one domain", o.SearchBase, accountName);
        }

        return found is [var only] ? only : null;
    }

    /// <summary>
    /// Who the server says signed in, from the "Who am I?" answer (RFC 4532): a DN (<c>dn:uid=x,ou=people,…</c>, from
    /// OpenLDAP and most servers) or an account name (<c>u:DOMAIN\x</c>, from Active Directory). Without an answer
    /// only a DN that was used to sign in is certain.
    /// </summary>
    internal static (string? Dn, string? AccountName) SignedInAs(string? authzId, string bindName)
    {
        var value = authzId?.Trim() ?? "";
        if (value.StartsWith("dn:", StringComparison.OrdinalIgnoreCase) && value.Length > 3)
        {
            return (value[3..].Trim(), null);
        }

        if (value.StartsWith("u:", StringComparison.OrdinalIgnoreCase))
        {
            var name = value[2..];
            name = name[(name.LastIndexOf('\\') + 1)..].Trim();
            if (name.Length > 0)
            {
                return (null, name);
            }
        }

        return bindName.Contains('=') ? (bindName, null) : (null, null);
    }

    private async Task<T?> TryAsync<T>(Func<Task<T?>> read, string username, string what) where T : class
    {
        try
        {
            return await read();
        }
        catch (LdapException ex)
        {
            logger.LogWarning("Signed in {Username} but could not read their {What}: {Result} {Message}", username, what, ex.ResultCode, ex.LdapErrorMessage);
            return null;
        }
    }

    private static string? Value(LdapAttributeSet set, string name) =>
        set.TryGetValue(name, out var attribute) && !string.IsNullOrWhiteSpace(attribute.StringValue) ? attribute.StringValue.Trim() : null;

    /// <summary>RFC 4515 escaping, for the user's own DN as returned by the server.</summary>
    private static string EscapeFilter(string value) => value
        .Replace("\\", "\\5c").Replace("*", "\\2a").Replace("(", "\\28").Replace(")", "\\29").Replace("\0", "\\00");

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex AccountName();
}
