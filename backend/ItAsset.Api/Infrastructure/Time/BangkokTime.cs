namespace ItAsset.Api.Infrastructure.Time;

/// <summary>Business dates ("today") are Thai dates. Thailand has no daylight saving, so UTC+7 is exact.</summary>
public static class BangkokTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateOnly Today(TimeProvider timeProvider) =>
        DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(Offset).DateTime);
}
