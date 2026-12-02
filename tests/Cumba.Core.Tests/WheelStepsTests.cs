using Cumba.Core.Input;

namespace Cumba.Core.Tests;

public static class WheelStepsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public static void AMouseNotchIsOneStep()
    {
        var steps = new WheelSteps();
        Expect.Equal(1, steps.Add(120, Start));
        Expect.Equal(-1, steps.Add(-120, Start.AddMilliseconds(50)));
        Expect.Equal(2, steps.Add(240, Start.AddMilliseconds(100)));
    }

    [Test]
    public static void TouchpadDeltasAddUpToANotch()
    {
        var steps = new WheelSteps();
        var moved = 0;
        for (var i = 0; i < 10; i++)
        {
            moved += steps.Add(30, Start.AddMilliseconds(i * 16));
        }
        // 300 in all: two notches, not ten.
        Expect.Equal(2, moved);
    }

    [Test]
    public static void APauseOrAChangeOfDirectionDropsTheLeftover()
    {
        var steps = new WheelSteps();
        Expect.Equal(0, steps.Add(100, Start));
        Expect.Equal(0, steps.Add(100, Start.AddSeconds(1)));
        Expect.Equal(0, steps.Add(-100, Start.AddSeconds(1.1)));
        Expect.Equal(-1, steps.Add(-30, Start.AddSeconds(1.2)));
    }
}
