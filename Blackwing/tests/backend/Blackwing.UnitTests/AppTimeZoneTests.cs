using Blackwing.Api.Platform.Time;

namespace Blackwing.UnitTests;

public sealed class AppTimeZoneTests
{
    [Fact]
    public void Today_uses_the_household_time_zone()
    {
        // 23:30 UTC on 30 June is already 1 July in Madrid (UTC+2 in summer).
        var zone = new AppTimeZone(new FixedTimeProvider(new DateTimeOffset(2026, 6, 30, 23, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateOnly(2026, 7, 1), zone.Today);
        Assert.Equal(TimeSpan.FromHours(2), zone.Now.Offset);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
