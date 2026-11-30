namespace Cumba.Core.Teleprompter;

/// <summary>The teleprompter's settings keys, ranges and defaults (the Mac's).</summary>
public static class TeleprompterOptions
{
    public const string TextKey = "teleprompter.text";
    public const string SpeedKey = "teleprompter.speed";
    public const string FontSizeKey = "teleprompter.fontSize";
    public const string HidesFromCaptureKey = "teleprompter.hidesFromCapture";

    /// <summary>Points a second.</summary>
    public static readonly (double Min, double Max) SpeedRange = (10, 120);
    public static readonly (double Min, double Max) FontSizeRange = (14, 36);
    public const double DefaultSpeed = 40;
    public const double DefaultFontSize = 22;
    public const bool DefaultHidesFromCapture = true;

    public static double Clamp(double value, (double Min, double Max) range) =>
        double.IsFinite(value) ? Math.Clamp(value, range.Min, range.Max) : range.Min;

    /// <summary>The script's line height: the Mac adds 30 % of the size between lines.</summary>
    public static double LineHeight(double fontSize) => Math.Round(fontSize * (1.33 + 0.3));
}

/// <summary>
/// Where the script is: points scrolled before this run, plus the time since it started at
/// the run's speed. A speed change mid-run starts a new run from where the text is, so it
/// doesn't jump. The view draws the motion on the compositor from these numbers.
/// </summary>
public sealed class TeleprompterClock
{
    private double speed = TeleprompterOptions.DefaultSpeed;

    public double OffsetBeforeRun { get; private set; }

    public DateTimeOffset? RunStartedAt { get; private set; }

    public bool IsRunning => RunStartedAt is not null;

    public double Speed => speed;

    /// <summary>Points scrolled now; the view stops it at the text's height.</summary>
    public double Offset(DateTimeOffset now) =>
        RunStartedAt is { } started ? OffsetBeforeRun + Math.Max(0, (now - started).TotalSeconds) * speed : OffsetBeforeRun;

    /// <summary>Starts scrolling; not without a script.</summary>
    public bool Start(DateTimeOffset now, double pointsPerSecond, bool hasScript)
    {
        if (IsRunning || !hasScript)
        {
            return false;
        }
        speed = TeleprompterOptions.Clamp(pointsPerSecond, TeleprompterOptions.SpeedRange);
        RunStartedAt = now;
        return true;
    }

    public bool Pause(DateTimeOffset now)
    {
        if (!IsRunning)
        {
            return false;
        }
        OffsetBeforeRun = Offset(now);
        RunStartedAt = null;
        return true;
    }

    /// <summary>Back to the top, paused.</summary>
    public void Restart()
    {
        RunStartedAt = null;
        OffsetBeforeRun = 0;
    }

    /// <summary>A new speed; while running it applies from where the text is now.</summary>
    public void SetSpeed(DateTimeOffset now, double pointsPerSecond)
    {
        var next = TeleprompterOptions.Clamp(pointsPerSecond, TeleprompterOptions.SpeedRange);
        if (IsRunning)
        {
            OffsetBeforeRun = Offset(now);
            RunStartedAt = now;
        }
        speed = next;
    }

    /// <summary>The offset drawn: never past the end of the text.</summary>
    public static double Visible(double offset, double textHeight) => Math.Clamp(offset, 0, Math.Max(0, textHeight));

    /// <summary>How long until the text has scrolled out, at this speed.</summary>
    public static TimeSpan Remaining(double offset, double textHeight, double pointsPerSecond) =>
        pointsPerSecond <= 0 || offset >= textHeight
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds((textHeight - offset) / pointsPerSecond);
}
