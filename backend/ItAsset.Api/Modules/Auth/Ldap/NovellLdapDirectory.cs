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
        var entry = await FindEntryAsync(connection, o, username, attributes, ct);
        // Strict directories let a person read only their own entry: read it by its DN when the search found nothing.
        if (entry is null && bindName.Contains('='))
        {
            entry = await TryAsync<LdapEntry>(async () => await connection.ReadAsync(bindName, attributes, ct), username, "own entry");
        }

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

    private async Task<LdapEntry?> FindEntryAsync(LdapConnection connection, LdapOptions o, string username, string[] attributes, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(o.SearchBase))
        {
            return null;
        }

        return await TryAsync<LdapEntry>(async () =>
        {
            var results = await connection.SearchAsync(o.SearchBase, LdapConnection.ScopeSub, string.Format(o.UserFilter, username), attributes, false, ct);
            return await results.HasMoreAsync(ct) ? await results.NextAsync(ct) : null;
        }, username, "entry search");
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
