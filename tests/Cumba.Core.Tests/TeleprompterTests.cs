using Cumba.Core.Teleprompter;

namespace Cumba.Core.Tests;

public static class TeleprompterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public static void RunsOnlyWithAScriptAndPausesWhereItIs()
    {
        var clock = new TeleprompterClock();
        Expect.False(clock.Start(T0, 40, hasScript: false));
        Expect.True(clock.Start(T0, 40, hasScript: true));
        Expect.False(clock.Start(T0, 40, hasScript: true));
        Expect.Near(80, clock.Offset(T0.AddSeconds(2)));
        Expect.True(clock.Pause(T0.AddSeconds(2)));
        Expect.Near(80, clock.Offset(T0.AddSeconds(10)));
        clock.Start(T0.AddSeconds(10), 40, hasScript: true);
        Expect.Near(120, clock.Offset(T0.AddSeconds(11)));
        clock.Restart();
        Expect.False(clock.IsRunning);
        Expect.Near(0, clock.Offset(T0.AddSeconds(20)));
    }

    [Test]
    public static void ASpeedChangeMidRunDoesNotJump()
    {
        var clock = new TeleprompterClock();
        clock.Start(T0, 40, hasScript: true);
        clock.SetSpeed(T0.AddSeconds(1), 100);
        Expect.Near(40, clock.Offset(T0.AddSeconds(1)));
        Expect.Near(140, clock.Offset(T0.AddSeconds(2)));
        // Out-of-range speeds are held to the Mac's range.
        clock.SetSpeed(T0.AddSeconds(2), 1000);
        Expect.Near(120, clock.Speed);
    }

    [Test]
    public static void TheTextStopsAtItsEnd()
    {
        Expect.Near(300, TeleprompterClock.Visible(450, 300));
        Expect.Near(0, TeleprompterClock.Visible(-5, 300));
        Expect.Equal(TimeSpan.FromSeconds(5), TeleprompterClock.Remaining(100, 300, 40));
        Expect.Equal(TimeSpan.Zero, TeleprompterClock.Remaining(300, 300, 40));
        Expect.Near(14, TeleprompterOptions.Clamp(2, TeleprompterOptions.FontSizeRange));
        Expect.Near(10, TeleprompterOptions.Clamp(double.NaN, TeleprompterOptions.SpeedRange));
    }
}
