using System.Text.Json.Serialization;

namespace ItAsset.Api.Modules.Users;

public sealed record UserDto(
    Guid Id,
    string Username,
    string FullName,
    string? Email,
    UserRole Role,
    Guid? DepartmentId,
    string? DepartmentName,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset? LockedUntil,
    DateTimeOffset CreatedAt,
    // Signs in with the organisation directory: its password is changed and reset there, not here.
    bool IsDirectoryAccount);

// JsonRequired: without it an omitted role would silently become Admin, the enum's default value.
public sealed record CreateUserRequest(
    string Username,
    string FullName,
    string? Email,
    [property: JsonRequired] UserRole Role,
    Guid? DepartmentId,
    string InitialPassword);

public sealed record UpdateUserRequest(
    string FullName,
    string? Email,
    [property: JsonRequired] UserRole Role,
    Guid? DepartmentId,
    [property: JsonRequired] bool IsActive);

public sealed record ResetPasswordRequest(string NewPassword);

public sealed record UserLookupDto(Guid Id, string Username, string FullName, string? DepartmentName);

public sealed class UserListQuery
{
    public string? Q { get; set; }
    public string? Role { get; set; }
    public bool? IsActive { get; set; }
}
