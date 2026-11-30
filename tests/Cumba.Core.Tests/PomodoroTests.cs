using Cumba.Core.Pomodoro;
using Cumba.Core.Settings;

namespace Cumba.Core.Tests;

public static class PomodoroTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public static void RoundsFollowFocusBreakAndALongBreakAfterFour()
    {
        var rounds = new PomodoroRounds();
        var seen = new List<PomodoroRound>();
        var counted = 0;
        for (var i = 0; i < 8; i++)
        {
            seen.Add(rounds.Round);
            if (rounds.Advance(countingFocus: true))
            {
                counted++;
            }
        }
        Expect.SequenceEqual(
            new[]
            {
                PomodoroRound.Focus, PomodoroRound.ShortBreak, PomodoroRound.Focus, PomodoroRound.ShortBreak,
                PomodoroRound.Focus, PomodoroRound.ShortBreak, PomodoroRound.Focus, PomodoroRound.LongBreak,
            },
            seen);
        Expect.Equal(PomodoroRound.Focus, rounds.Round);
        Expect.Equal(0, rounds.FinishedInSet);
        Expect.Equal(4, counted);
    }

    [Test]
    public static void ASkippedFocusRoundDoesNotCount()
    {
        var rounds = new PomodoroRounds();
        Expect.False(rounds.Skip());
        Expect.Equal(PomodoroRound.ShortBreak, rounds.Round);
        Expect.Equal(0, rounds.FinishedInSet);
        // Skipping a round that runs or is paused starts the next one.
        rounds.Start(TimeSpan.FromMinutes(5), T0);
        rounds.Pause(T0.AddMinutes(1));
        Expect.True(rounds.Skip());
        Expect.Equal(PomodoroRound.Focus, rounds.Round);
        Expect.True(rounds.Run.IsStopped);
    }

    [Test]
    public static void PauseKeepsWhatIsLeftAndResetGoesBackToTheFirstFocus()
    {
        var rounds = new PomodoroRounds();
        Expect.Equal(T0.AddMinutes(25), rounds.Start(TimeSpan.FromMinutes(25), T0));
        Expect.True(rounds.Pause(T0.AddMinutes(10)));
        Expect.Equal(TimeSpan.FromMinutes(15), rounds.Run.Remaining(TimeSpan.FromMinutes(25), T0.AddHours(1)));
        Expect.Equal(T0.AddMinutes(35), rounds.Start(TimeSpan.FromMinutes(25), T0.AddMinutes(20)));
        rounds.Advance(countingFocus: true);
        rounds.Reset();
        Expect.Equal(PomodoroRound.Focus, rounds.Round);
        Expect.Equal(0, rounds.FinishedInSet);
        Expect.True(rounds.Run.IsStopped);
    }

    [Test]
    public static void LengthsComeFromSettingsWithinTheMacsRanges()
    {
        Expect.Equal(PomodoroLengths.Default, PomodoroLengths.From(new AppSettings()));
        var settings = new AppSettings()
            .WithValue(PomodoroKeys.Focus, 50.0)
            .WithValue(PomodoroKeys.ShortBreak, 0.0)
            .WithValue(PomodoroKeys.LongBreak, 22.0);
        var lengths = PomodoroLengths.From(settings);
        Expect.Equal(50, lengths.Focus);
        Expect.Equal(1, lengths.ShortBreak);
        Expect.Equal(20, lengths.LongBreak);
        Expect.Equal(90, PomodoroLengths.Snap(400, PomodoroLengths.FocusRange));
        Expect.Equal(50, lengths.MinutesOf(PomodoroRound.Focus));
        Expect.Equal(20, lengths.MinutesOf(PomodoroRound.LongBreak));
    }

    [Test]
    public static void TheDailyCountKeyIsTheMacs()
    {
        Expect.Equal("pomodoro.finished.2026-11-3", PomodoroKeys.CountKey(new DateTime(2026, 11, 3)));
        Expect.Equal("pomodoro.focusMinutes", PomodoroKeys.Focus);
        Expect.Equal("pomodoro.continuesAutomatically", PomodoroKeys.Continues);
        Expect.Equal(TimeSpan.FromSeconds(8), PomodoroRounds.EndedDuration);
    }
}
