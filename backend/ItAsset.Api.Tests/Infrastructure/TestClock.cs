namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Settable clock for tests. Unlike FakeTimeProvider it may be moved backwards (reset between tests).</summary>
public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = TimeProvider.System.GetUtcNow();

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan delta) => Now = Now.Add(delta);
}
