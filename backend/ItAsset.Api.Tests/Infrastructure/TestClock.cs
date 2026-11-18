namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Settable clock for tests. Unlike FakeTimeProvider it may be moved backwards (reset between tests).</summary>
public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = CurrentTime();

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan delta) => Now = Now.Add(delta);

    public void Reset() => Now = CurrentTime();

    // Whole microseconds: what PostgreSQL stores, so values compare equal after a round trip.
    private static DateTimeOffset CurrentTime()
    {
        var now = TimeProvider.System.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
