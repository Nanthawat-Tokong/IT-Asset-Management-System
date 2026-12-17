using System.Security.Cryptography;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Auth.Ldap;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ItAsset.Api.Modules.Auth;

/// <summary>
/// Chooses where a password is checked. Local accounts (including the first administrator, kept as a way in when
/// the directory is down) always use their own password. With the directory enabled, every other name is checked
/// against it, and the account is created or refreshed from what the directory says. The app still decides
/// whether the account may sign in: deactivation and the lockout after failed attempts apply to both.
/// </summary>
public sealed class DirectoryAuthProvider(
    LocalAuthProvider local,
    ILdapDirectory directory,
    IOptions<LdapOptions> options,
    AppDbContext db,
    IPasswordHasher hasher,
    TimeProvider timeProvider,
    ILogger<DirectoryAuthProvider> logger) : IAuthProvider
{
    public async Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            return await local.AuthenticateAsync(username, password, ct);
        }

        var normalized = User.NormalizeUsername(username);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == normalized, ct);
        if (user is null || user.AuthProvider != User.LocalProvider)
        {
            return await AuthenticateWithDirectoryAsync(normalized, password, user, ct);
        }

        return await local.AuthenticateAsync(username, password, ct);
    }

    private async Task<AuthResult> AuthenticateWithDirectoryAsync(string username, string password, User? user, CancellationToken ct)
    {
        if (user is { IsActive: false })
        {
            hasher.VerifyAgainstDummy(password);
            return new AuthResult(AuthStatus.InvalidCredentials, user);
        }

        if (user?.LockedUntil > timeProvider.GetUtcNow())
        {
            return new AuthResult(AuthStatus.Locked, user);
        }

        LdapIdentity? identity;
        try
        {
            identity = await directory.AuthenticateAsync(username, password, ct);
        }
        catch (DirectoryUnavailableException ex)
        {
            logger.LogError(ex, "Directory sign-in failed for {Username}", username);
            throw new ServiceUnavailableException(ex.Message);
        }

        if (identity is null)
        {
            if (user is not null)
            {
                await local.RecordFailureAsync(user.Id, timeProvider.GetUtcNow(), ct);
            }

            return new AuthResult(AuthStatus.InvalidCredentials, user);
        }

        return new AuthResult(AuthStatus.Success, await SyncAccountAsync(username, identity, ct));
    }

    /// <summary>Creates the account on the first sign-in and keeps its name, e-mail and (if mapped) role current.</summary>
    private async Task<User> SyncAccountAsync(string username, LdapIdentity identity, CancellationToken ct)
    {
        var o = options.Value;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Username == username, ct);
        if (user is null)
        {
            user = new User
            {
                Username = username,
                AuthProvider = User.DirectoryProvider,
                // Never usable: the password lives in the directory only.
                PasswordHash = hasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
                Role = o.MapsGroups ? RoleFromGroups(identity.Groups) : o.DefaultRole,
                MustChangePassword = false,
            };
            db.Users.Add(user);
        }
        else if (o.MapsGroups)
        {
            user.Role = RoleFromGroups(identity.Groups);
        }

        user.ExternalId = Limit(identity.DistinguishedName, 200);
        user.FullName = Limit(identity.FullName, 200) ?? (user.FullName.Length > 0 ? user.FullName : username);
        user.Email = Limit(identity.Email, 200) ?? user.Email;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (db.Entry(user).State == EntityState.Added)
        {
            // Two first sign-ins at once: the other one created the account. Use it.
            db.Entry(user).State = EntityState.Detached;
            return await db.Users.AsNoTracking().SingleAsync(u => u.Username == username, ct);
        }

        return user;
    }

    private UserRole RoleFromGroups(IReadOnlyList<string> groups)
    {
        var o = options.Value;
        if (o.AdminGroupNames.Any(wanted => groups.Any(group => SameGroup(group, wanted))))
        {
            return UserRole.Admin;
        }

        return o.StaffGroupNames.Any(wanted => groups.Any(group => SameGroup(group, wanted))) ? UserRole.Staff : o.DefaultRole;
    }

    /// <summary>A configured group matches a full DN, or the DN's first CN/name part.</summary>
    private static bool SameGroup(string groupDn, string wanted)
    {
        if (string.Equals(groupDn.Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var first = groupDn.Split(',', 2)[0];
        var name = first.Contains('=') ? first[(first.IndexOf('=') + 1)..] : first;
        return string.Equals(name.Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string? Limit(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= length ? value.Trim() : value.Trim()[..length];
}
