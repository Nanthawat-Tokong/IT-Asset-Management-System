using ItAsset.Api.Infrastructure.Http;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ItAsset.Api.Infrastructure.Persistence;

/// <summary>Stores enums as UPPER_SNAKE text, the same spelling the API uses.</summary>
public sealed class UpperSnakeEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => UpperSnake.Name(value),
    text => Parse(text))
    where TEnum : struct, Enum
{
    private static TEnum Parse(string text) =>
        UpperSnake.TryParse<TEnum>(text, out var value)
            ? value
            : throw new InvalidOperationException($"Unknown {typeof(TEnum).Name} value in the database: '{text}'.");
}
