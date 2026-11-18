using System.Text.Json;

namespace ItAsset.Api.Infrastructure.Http;

/// <summary>UPPER_SNAKE names for enums (IN_USE, LOGIN_FAILED) — the API and database spelling.</summary>
public static class UpperSnake
{
    public static string Name<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());

    /// <summary>Accepts only UPPER_SNAKE names (any letter case). Numbers and PascalCase names are rejected.</summary>
    public static bool TryParse<TEnum>(string? text, out TEnum value) where TEnum : struct, Enum
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();
        foreach (var option in Enum.GetValues<TEnum>())
        {
            if (string.Equals(Name(option), candidate, StringComparison.OrdinalIgnoreCase))
            {
                value = option;
                return true;
            }
        }

        return false;
    }
}
