using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Users;

public static class UserLocks
{
    /// <summary>
    /// Locks a user until the transaction ends and returns the current row. Everything that starts or ends
    /// a session, or changes a password or status, takes this lock first, so for one user those actions
    /// run one at a time. Slow password hashing belongs before the lock, with its input confirmed after.
    /// </summary>
    public static async Task<User?> LockUserAsync(this AppDbContext db, Guid userId, CancellationToken ct) =>
        (await db.LockUsersAsync([userId], ct)).SingleOrDefault();

    /// <summary>Locks several users, always in id order, so two requests can never wait for each other.</summary>
    public static Task<List<User>> LockUsersAsync(this AppDbContext db, IEnumerable<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToArray();
        return db.Users
            .FromSql($"SELECT * FROM users WHERE id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE")
            .AsTracking()
            .ToListAsync(ct);
    }
}
