using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Users;

public sealed class UsersService(
    AppDbContext db,
    AuthService auth,
    IPasswordHasher passwordHasher,
    IAuditWriter audit,
    ICurrentUser currentUser)
{
    private const int LookupLimit = 20;

    private static readonly Expression<Func<User, UserDto>> ToDto = u => new UserDto(
        u.Id,
        u.Username,
        u.FullName,
        u.Email,
        u.Role,
        u.DepartmentId,
        u.Department != null ? u.Department.Name : null,
        u.IsActive,
        u.MustChangePassword,
        u.LockedUntil,
        u.CreatedAt,
        u.AuthProvider != User.LocalProvider);

    public Task<PagedResult<UserDto>> ListAsync(UserListQuery filter, PageQuery page, CancellationToken ct)
    {
        var query = Search(db.Users.AsNoTracking(), filter.Q);

        if (!string.IsNullOrWhiteSpace(filter.Role))
        {
            if (!UpperSnake.TryParse<UserRole>(filter.Role, out var role))
            {
                throw new ValidationFailedException("role", "บทบาทไม่ถูกต้อง");
            }

            query = query.Where(u => u.Role == role);
        }

        if (filter.IsActive is { } isActive)
        {
            query = query.Where(u => u.IsActive == isActive);
        }

        return query.OrderBy(u => u.Username).Select(ToDto).ToPagedResultAsync(page, ct);
    }

    public Task<List<UserLookupDto>> LookupAsync(string? q, CancellationToken ct) =>
        Search(db.Users.AsNoTracking().Where(u => u.IsActive), q)
            .OrderBy(u => u.Username)
            .Take(LookupLimit)
            .Select(u => new UserLookupDto(u.Id, u.Username, u.FullName, u.Department != null ? u.Department.Name : null))
            .ToListAsync(ct);

    public async Task<UserDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        // Hashing is slow, so it happens before anything is locked.
        var passwordHash = passwordHasher.Hash(request.InitialPassword);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockForAdminChangeAsync(targetId: null, ct);

        var username = User.NormalizeUsername(request.Username);
        if (await db.Users.AnyAsync(u => u.Username == username, ct))
        {
            throw new DomainException("ชื่อผู้ใช้นี้มีอยู่แล้ว");
        }

        await EnsureDepartmentUsableAsync(request.DepartmentId, ct);

        var user = new User
        {
            Username = username,
            PasswordHash = passwordHash,
            FullName = request.FullName.Trim(),
            Email = TextNormalize.TrimToNull(request.Email),
            Role = request.Role,
            DepartmentId = request.DepartmentId,
            MustChangePassword = true,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(user.Id, ct);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await LockForAdminChangeAsync(id, ct) ?? throw new NotFoundException();
        if (id == currentUser.UserId && (request.Role != user.Role || !request.IsActive))
        {
            throw new DomainException(Messages.CannotChangeSelf);
        }

        if (request.DepartmentId != user.DepartmentId)
        {
            await EnsureDepartmentUsableAsync(request.DepartmentId, ct);
        }

        var deactivated = user.IsActive && !request.IsActive;
        if (request.Role != user.Role)
        {
            audit.Add(
                AuditAction.RoleChange,
                nameof(User),
                user.Id.ToString(),
                before: new { role = user.Role },
                after: new { role = request.Role });
        }

        user.FullName = request.FullName.Trim();
        user.Email = TextNormalize.TrimToNull(request.Email);
        user.Role = request.Role;
        user.DepartmentId = request.DepartmentId;
        user.IsActive = request.IsActive;

        await db.SaveChangesAsync(ct);
        if (deactivated)
        {
            await auth.RevokeAllAsync(user.Id, ct);
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(user.Id, ct);
    }

    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        // Hashing is slow, so it happens before the user is locked.
        var passwordHash = passwordHasher.Hash(request.NewPassword);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await LockForAdminChangeAsync(id, ct) ?? throw new NotFoundException();
        if (user.AuthProvider != User.LocalProvider)
        {
            throw new DomainException(Messages.DirectoryPasswordElsewhere);
        }

        user.PasswordHash = passwordHash;
        user.MustChangePassword = true;
        user.FailedLoginCount = 0;
        user.LockedUntil = null;

        await db.SaveChangesAsync(ct);
        await auth.RevokeAllAsync(user.Id, ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// Locks the caller and the target, then confirms from the database that the caller is still an active
    /// administrator: their access token may be older than a demotion, deactivation or password reset.
    /// </summary>
    private async Task<User?> LockForAdminChangeAsync(Guid? targetId, CancellationToken ct)
    {
        var callerId = currentUser.UserId ?? throw new ForbiddenException();
        var users = await db.LockUsersAsync(targetId is { } id ? [callerId, id] : [callerId], ct);

        var caller = users.SingleOrDefault(u => u.Id == callerId);
        if (caller is not { IsActive: true, Role: UserRole.Admin, MustChangePassword: false })
        {
            throw new ForbiddenException();
        }

        return users.SingleOrDefault(u => u.Id == targetId);
    }

    private async Task EnsureDepartmentUsableAsync(Guid? departmentId, CancellationToken ct)
    {
        if (departmentId is { } id && !await db.Departments.AnyAsync(d => d.Id == id && d.IsActive, ct))
        {
            throw new ValidationFailedException("departmentId", "ไม่พบหน่วยงานที่เลือกหรือถูกปิดใช้งาน");
        }
    }

    private static IQueryable<User> Search(IQueryable<User> users, string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return users;
        }

        var pattern = LikePattern.Contains(q);
        return users.Where(u =>
            EF.Functions.ILike(u.Username, pattern)
            || EF.Functions.ILike(u.FullName, pattern)
            || (u.Email != null && EF.Functions.ILike(u.Email, pattern)));
    }
}
