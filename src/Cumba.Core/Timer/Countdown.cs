namespace Cumba.Core.Timers;

/// <summary>
/// A countdown's run: stopped, running to an end time, or paused with what was left. It knows
/// no clock; callers pass the time in and wake once at <see cref="EndsAt"/>, so nothing polls.
/// </summary>
/// <param name="Left">What was left when it was paused.</param>
public readonly record struct CountdownRun(DateTimeOffset? EndsAt, TimeSpan? Left)
{
    public static CountdownRun Stopped => default;

    public bool IsRunning => EndsAt is not null;
    public bool IsPaused => EndsAt is null && Left is not null;
    public bool IsStopped => EndsAt is null && Left is null;

    /// <summary>Runs on from where it was paused, otherwise for <paramref name="length"/> from now.</summary>
    public CountdownRun Start(TimeSpan length, DateTimeOffset now) => new(now + (IsPaused ? Left!.Value : length), null);

    public CountdownRun Pause(DateTimeOffset now) => EndsAt is { } end ? new(null, Positive(end - now)) : this;

    /// <summary>What is left now; a stopped countdown has its whole length.</summary>
    public TimeSpan Remaining(TimeSpan length, DateTimeOffset now) => EndsAt is { } end ? Positive(end - now) : Left ?? length;

    /// <summary>Running and its end time has come.</summary>
    public bool IsDue(DateTimeOffset now) => EndsAt is { } end && end <= now;

    private static TimeSpan Positive(TimeSpan value) => value > TimeSpan.Zero ? value : TimeSpan.Zero;
}

public enum CountdownPhase
{
    Idle,
    Running,
    Paused,
    Finished,
}

/// <summary>
/// The Mac's timer widget: a length picked from the presets, then running, paused or finished.
/// A new length can be picked only while it isn't running or paused, as on the Mac.
/// </summary>
public sealed class CountdownTimer(TimeSpan length)
{
    /// <summary>The Mac's preset lengths, in minutes.</summary>
    public static IReadOnlyList<int> PresetMinutes { get; } = [5, 15, 25, 50];

    public const int DefaultMinutes = 25;

    /// <summary>Live activity ids, the Mac's.</summary>
    public const string RunningId = "timer.running";
    public const string FinishedId = "timer.finished";

    /// <summary>How long "Done" stays beside the notch.</summary>
    public static readonly TimeSpan FinishedDuration = TimeSpan.FromSeconds(10);

    public TimeSpan Length { get; private set; } = length;
    public CountdownRun Run { get; private set; }
    public bool IsFinished { get; private set; }

    public CountdownPhase Phase =>
        IsFinished ? CountdownPhase.Finished
        : Run.IsRunning ? CountdownPhase.Running
        : Run.IsPaused ? CountdownPhase.Paused
        : CountdownPhase.Idle;

    /// <summary>Running or paused: the presets give way to pause and reset.</summary>
    public bool IsActive => Run.IsRunning || Run.IsPaused;

    /// <summary>Picks a length; false (nothing changes) while running or paused.</summary>
    public bool Select(TimeSpan newLength)
    {
        if (IsActive)
        {
            return false;
        }
        Length = newLength;
        IsFinished = false;
        return true;
    }

    /// <summary>Starts, or resumes a paused timer; returns the end time.</summary>
    public DateTimeOffset Start(DateTimeOffset now)
    {
        Run = Run.Start(Length, now);
        IsFinished = false;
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

    public void Reset()
    {
        Run = CountdownRun.Stopped;
        IsFinished = false;
    }

    /// <summary>Ends a running timer whose time has come; false when it isn't due yet.</summary>
    public bool Finish(DateTimeOffset now)
    {
        if (!Run.IsDue(now))
        {
            return false;
        }
        Run = CountdownRun.Stopped;
        IsFinished = true;
        return true;
    }

    public TimeSpan Remaining(DateTimeOffset now) => IsFinished ? TimeSpan.Zero : Run.Remaining(Length, now);
}
