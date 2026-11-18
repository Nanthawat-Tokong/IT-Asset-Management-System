using ItAsset.Api.Modules.Users;

namespace ItAsset.Api.Infrastructure.Auth;

/// <summary>Who is making the current request. All values are null outside an authenticated request.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    UserRole? Role { get; }
    string? IpAddress { get; }
}
