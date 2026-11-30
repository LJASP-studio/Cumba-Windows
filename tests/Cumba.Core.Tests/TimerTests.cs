using Cumba.Core.Timers;

namespace Cumba.Core.Tests;

public static class TimerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public static void StartPauseResumeAndReset()
    {
        var timer = new CountdownTimer(TimeSpan.FromMinutes(25));
        Expect.True(timer.Select(TimeSpan.FromMinutes(5)));
        Expect.Equal(TimeSpan.FromMinutes(5), timer.Length);
        Expect.Equal(CountdownPhase.Idle, timer.Phase);

        Expect.Equal(T0.AddMinutes(5), timer.Start(T0));
        Expect.True(timer.IsActive);
        Expect.Equal(CountdownPhase.Running, timer.Phase);
        // No new length while it runs, as on the Mac.
        Expect.False(timer.Select(TimeSpan.FromMinutes(15)));

        Expect.True(timer.Pause(T0.AddSeconds(10)));
        Expect.Equal(CountdownPhase.Paused, timer.Phase);
        Expect.Equal(TimeSpan.FromSeconds(290), timer.Remaining(T0.AddHours(1)));
        Expect.False(timer.Pause(T0.AddSeconds(20)));

        // Resuming runs on from what was left.
        Expect.Equal(T0.AddSeconds(100 + 290), timer.Start(T0.AddSeconds(100)));
        timer.Reset();
        Expect.Equal(CountdownPhase.Idle, timer.Phase);
        Expect.Equal(TimeSpan.FromMinutes(5), timer.Remaining(T0));
    }

    [Test]
    public static void ItFinishesOnlyWhenItsTimeHasCome()
    {
        var timer = new CountdownTimer(TimeSpan.FromMinutes(5));
        timer.Start(T0);
        Expect.False(timer.Finish(T0.AddMinutes(4)));
        Expect.Equal(CountdownPhase.Running, timer.Phase);
        Expect.True(timer.Finish(T0.AddMinutes(5)));
        Expect.Equal(CountdownPhase.Finished, timer.Phase);
        Expect.False(timer.IsActive);
        Expect.Equal(TimeSpan.Zero, timer.Remaining(T0.AddMinutes(6)));
        // A finished timer starts again from its length, or takes a new one.
        Expect.Equal(T0.AddMinutes(15), timer.Start(T0.AddMinutes(10)));
        timer.Reset();
        timer.Start(T0);
        timer.Finish(T0.AddMinutes(5));
        Expect.True(timer.Select(TimeSpan.FromMinutes(15)));
        Expect.Equal(CountdownPhase.Idle, timer.Phase);
    }

    [Test]
    public static void ThePresetsAndIdsAreTheMacs()
    {
        Expect.SequenceEqual(new[] { 5, 15, 25, 50 }, CountdownTimer.PresetMinutes);
        Expect.Equal(25, CountdownTimer.DefaultMinutes);
        Expect.Equal("timer.running", CountdownTimer.RunningId);
        Expect.Equal("timer.finished", CountdownTimer.FinishedId);
        Expect.Equal(TimeSpan.FromSeconds(10), CountdownTimer.FinishedDuration);
    }

    [Test]
    public static void TheCountdownRoundsUpToTheSecond()
    {
        Expect.Equal("5:00", CountdownText.Format(TimeSpan.FromMinutes(5)));
        Expect.Equal("5:00", CountdownText.Format(TimeSpan.FromSeconds(299.2)));
        Expect.Equal("4:59", CountdownText.Format(TimeSpan.FromSeconds(298.9)));
        Expect.Equal("0:01", CountdownText.Format(TimeSpan.FromMilliseconds(1)));
        Expect.Equal("0:00", CountdownText.Format(TimeSpan.Zero));
        Expect.Equal("0:00", CountdownText.Format(TimeSpan.FromSeconds(-3)));
        Expect.Equal("50:00", CountdownText.Format(TimeSpan.FromMinutes(50)));
        Expect.Equal("59:59", CountdownText.Format(TimeSpan.FromSeconds(3599)));
        Expect.Equal("1:00:00", CountdownText.Format(TimeSpan.FromSeconds(3599.5)));
        Expect.Equal("1:30:00", CountdownText.Format(TimeSpan.FromMinutes(90)));
    }

    [Test]
    public static void TheTextChangesOnTheSecondsEdge()
    {
        Expect.Equal<TimeSpan?>(TimeSpan.FromMilliseconds(300), CountdownText.NextChange(TimeSpan.FromMilliseconds(299_300)));
        Expect.Equal<TimeSpan?>(TimeSpan.FromSeconds(1), CountdownText.NextChange(TimeSpan.FromSeconds(300)));
        Expect.Equal<TimeSpan?>(TimeSpan.FromMilliseconds(400), CountdownText.NextChange(TimeSpan.FromMilliseconds(400)));
        Expect.Equal<TimeSpan?>(null, CountdownText.NextChange(TimeSpan.Zero));
        // Never sooner than the next second for a whole number of seconds: one change a second at most.
        Expect.True(CountdownText.NextChange(TimeSpan.FromSeconds(42)) <= TimeSpan.FromSeconds(1));
    }

    [Test]
    public static void DurationsReadAsTheMacWritesThem()
    {
        const string nbsp = " ";
        Expect.Equal($"2{nbsp}hr, 15{nbsp}min", DurationText.Abbreviated(TimeSpan.FromMinutes(135), "en"));
        Expect.Equal($"45{nbsp}min", DurationText.Abbreviated(TimeSpan.FromMinutes(45), "en"));
        Expect.Equal($"3{nbsp}hr", DurationText.Abbreviated(TimeSpan.FromHours(3), "en"));
        Expect.Equal($"0{nbsp}min", DurationText.Abbreviated(TimeSpan.FromSeconds(20), "en"));
        Expect.Equal($"2{nbsp}sa 15{nbsp}dk", DurationText.Abbreviated(TimeSpan.FromMinutes(135), "tr"));
        Expect.Equal($"2{nbsp}h y 15{nbsp}min", DurationText.Abbreviated(TimeSpan.FromMinutes(135), "es-419"));
        Expect.Equal($"2{nbsp}h et 15{nbsp}min", DurationText.Abbreviated(TimeSpan.FromMinutes(135), "fr"));

        Expect.Equal($"30{nbsp}minutes", DurationText.Wide(TimeSpan.FromMinutes(30), "en"));
        Expect.Equal($"1{nbsp}hour", DurationText.Wide(TimeSpan.FromHours(1), "en"));
        Expect.Equal($"2{nbsp}hours", DurationText.Wide(TimeSpan.FromHours(2), "en"));
        Expect.Equal($"1{nbsp}hour, 30{nbsp}minutes", DurationText.Wide(TimeSpan.FromMinutes(90), "en"));
        Expect.Equal($"2{nbsp}saat", DurationText.Wide(TimeSpan.FromHours(2), "tr"));
        Expect.Equal($"30{nbsp}dakika", DurationText.Wide(TimeSpan.FromMinutes(30), "tr"));
        Expect.Equal($"1{nbsp}hora", DurationText.Wide(TimeSpan.FromHours(1), "es"));
        Expect.Equal($"2{nbsp}horas", DurationText.Wide(TimeSpan.FromHours(2), "es"));
        Expect.Equal($"1{nbsp}heure", DurationText.Wide(TimeSpan.FromHours(1), "fr"));
        Expect.Equal($"2{nbsp}heures", DurationText.Wide(TimeSpan.FromHours(2), "fr"));

        Expect.Equal($"90{nbsp}min", DurationText.Minutes(90, "en"));
        Expect.Equal($"25{nbsp}dk", DurationText.Minutes(25, "tr"));
    }
}
