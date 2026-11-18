using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ItAsset.Api.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = "itasset";
    public string Audience { get; set; } = "itasset";
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public bool HasValidKey => Encoding.UTF8.GetByteCount(SigningKey) >= MinimumKeyBytes;

    public SymmetricSecurityKey CreateKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}
