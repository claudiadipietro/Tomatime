using Tomatime.Api.Services;

namespace Tomatime.Api.Tests;

public sealed class SessionTestClockTests
{
    [Fact]
    public void AdvancesEachSessionIndependentlyAndAccumulatesOffsets()
    {
        var clock = new SessionTestClock(true);
        var before = DateTime.UtcNow;
        clock.Advance(1, 1500);
        clock.Advance(1, 60);
        clock.Advance(2, 300);
        var after = DateTime.UtcNow;

        Assert.InRange(clock.UtcNow(1), before.AddSeconds(1559), after.AddSeconds(1561));
        Assert.InRange(clock.UtcNow(2), before.AddSeconds(299), after.AddSeconds(301));
        Assert.InRange(clock.UtcNow(3), before.AddSeconds(-1), after.AddSeconds(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3601)]
    public void RejectsAdvancesOutsideTheAllowedRange(int seconds)
    {
        var clock = new SessionTestClock(true);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(1, seconds));
    }

    [Fact]
    public void DisabledClockRejectsAdvancement()
    {
        var clock = new SessionTestClock(false);
        Assert.False(clock.Enabled);
        Assert.Throws<InvalidOperationException>(() => clock.Advance(1, 60));
    }
}
