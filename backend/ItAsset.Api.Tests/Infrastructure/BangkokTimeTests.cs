using ItAsset.Api.Infrastructure.Time;

namespace ItAsset.Api.Tests.Infrastructure;

public class BangkokTimeTests
{
    [Fact]
    public void Today_rolls_over_at_midnight_bangkok_time()
    {
        var clock = new TestClock { Now = new DateTimeOffset(2026, 11, 17, 17, 0, 0, TimeSpan.Zero) }; // 00:00 on 18 Nov in Bangkok

        BangkokTime.Today(clock).Should().Be(new DateOnly(2026, 11, 18));
    }

    [Fact]
    public void Today_is_still_previous_day_one_minute_before_bangkok_midnight()
    {
        var clock = new TestClock { Now = new DateTimeOffset(2026, 11, 17, 16, 59, 0, TimeSpan.Zero) }; // 23:59 on 17 Nov in Bangkok

        BangkokTime.Today(clock).Should().Be(new DateOnly(2026, 11, 17));
    }
}
