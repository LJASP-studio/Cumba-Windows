using System.Globalization;
using Cumba.Core.Settings;
using Cumba.Core.Timers;

namespace Cumba.Core.Pomodoro;

public enum PomodoroRound
{
    Focus,
    ShortBreak,
    LongBreak,
}

/// <summary>Pomodoro's settings keys, the Mac's UserDefaults names.</summary>
public static class PomodoroKeys
{
    public const string Focus = "pomodoro.focusMinutes";
    public const string ShortBreak = "pomodoro.shortBreakMinutes";
    public const string LongBreak = "pomodoro.longBreakMinutes";
    public const string Continues = "pomodoro.continuesAutomatically";

    /// <summary>Finished focus rounds are counted per day under this prefix and the date.</summary>
    public const string CountPrefix = "pomodoro.finished.";

    /// <summary>The Mac's key for a day's count: year, month and day without leading zeros.</summary>
    public static string CountKey(DateTime day) =>
        CountPrefix + string.Create(CultureInfo.InvariantCulture, $"{day.Year}-{day.Month}-{day.Day}");
}

/// <summary>The lengths of the three rounds in minutes, within the Mac's steppers' ranges.</summary>
public sealed record PomodoroLengths(int Focus, int ShortBreak, int LongBreak)
{
    public static readonly PomodoroLengths Default = new(25, 5, 15);

    public static readonly (int Min, int Max, int Step) FocusRange = (5, 90, 5);
    public static readonly (int Min, int Max, int Step) ShortBreakRange = (1, 30, 1);
    public static readonly (int Min, int Max, int Step) LongBreakRange = (5, 60, 5);

    public int MinutesOf(PomodoroRound round) => round switch
    {
        PomodoroRound.ShortBreak => ShortBreak,
        PomodoroRound.LongBreak => LongBreak,
        _ => Focus,
    };

    /// <summary>The lengths in the settings, each kept in its range and on its step.</summary>
    public static PomodoroLengths From(AppSettings settings) => new(
        Snap(settings.GetNumber(PomodoroKeys.Focus, Default.Focus), FocusRange),
        Snap(settings.GetNumber(PomodoroKeys.ShortBreak, Default.ShortBreak), ShortBreakRange),
        Snap(settings.GetNumber(PomodoroKeys.LongBreak, Default.LongBreak), LongBreakRange));

    public static int Snap(double value, (int Min, int Max, int Step) range)
    {
        if (double.IsNaN(value))
        {
            return range.Min;
        }
        var clamped = Math.Clamp(value, range.Min, range.Max);
        var steps = Math.Round((clamped - range.Min) / range.Step, MidpointRounding.AwayFromZero);
        return Math.Min(range.Max, range.Min + (int)steps * range.Step);
    }
}

/// <summary>
/// The Mac's Pomodoro rounds: a focus round, then a short break, and a long break after every
/// fourth focus round. A focus round that runs to its end counts; a skipped one doesn't.
/// </summary>
public sealed class PomodoroRounds
{
    public const int RoundsPerSet = 4;

    /// <summary>Live activity ids, the Mac's.</summary>
    public const string RunningId = "pomodoro.running";
    public const string EndedId = "pomodoro.ended";

    /// <summary>How long "Break time" or "Back to focus" stays beside the notch.</summary>
    public static readonly TimeSpan EndedDuration = TimeSpan.FromSeconds(8);

    public PomodoroRound Round { get; private set; }
    public CountdownRun Run { get; private set; }

    /// <summary>Focus rounds finished in the current set (0–3).</summary>
    public int FinishedInSet { get; private set; }

    public static bool IsBreak(PomodoroRound round) => round != PomodoroRound.Focus;

    /// <summary>Starts the round, or resumes it when paused; returns the end time.</summary>
    public DateTimeOffset Start(TimeSpan length, DateTimeOffset now)
    {
        Run = Run.Start(length, now);
        return Run.EndsAt!.Value;
    }

    /// <summary>False when it wasn't running.</summary>
    public bool Pause(DateTimeOffset now)
    {
        if (!Run.IsRunning)
        {
            return false;
        }
        Run = Run.Pause(now);
        return true;
    }

    /// <summary>Moves to the next round, stopped; true when a finished focus round was counted.</summary>
    public bool Advance(bool countingFocus)
    {
        Run = CountdownRun.Stopped;
        var counted = false;
        switch (Round)
        {
            case PomodoroRound.Focus:
                if (countingFocus)
                {
                    FinishedInSet++;
                    counted = true;
                }
                Round = FinishedInSet >= RoundsPerSet ? PomodoroRound.LongBreak : PomodoroRound.ShortBreak;
                break;
            case PomodoroRound.ShortBreak:
                Round = PomodoroRound.Focus;
                break;
            case PomodoroRound.LongBreak:
                FinishedInSet = 0;
                Round = PomodoroRound.Focus;
                break;
        }
        return counted;
    }

    /// <summary>Ends the round early without counting it; true when it was running or paused, so the next one starts.</summary>
    public bool Skip()
    {
        var wasGoing = !Run.IsStopped;
        Advance(countingFocus: false);
        return wasGoing;
    }

    public void Reset()
    {
        Run = CountdownRun.Stopped;
        Round = PomodoroRound.Focus;
        FinishedInSet = 0;
    }
}
