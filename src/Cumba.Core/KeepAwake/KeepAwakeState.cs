namespace Cumba.Core.KeepAwake;

/// <summary>
/// The Mac's Keep Awake: on for one of its lengths or until turned off, then off again by
/// itself. It knows no clock; the caller passes the time in and wakes once at the end.
/// </summary>
public sealed class KeepAwakeState
{
    /// <summary>The Mac's live activity id.</summary>
    public const string ActivityId = "keepAwake";

    /// <summary>Lengths offered, in minutes; null keeps it on until turned off.</summary>
    public static IReadOnlyList<int?> Durations { get; } = [30, 60, 120, null];

    public bool IsOn { get; private set; }

    /// <summary>End of a timed session; null while off or on without a limit.</summary>
    public DateTimeOffset? EndsAt { get; private set; }

    /// <param name="length">How long; null until turned off.</param>
    public void TurnOn(TimeSpan? length, DateTimeOffset now)
    {
        IsOn = true;
        EndsAt = length is { } l ? now + l : null;
    }

    public void TurnOff()
    {
        IsOn = false;
        EndsAt = null;
    }

    /// <summary>On for a while and that while is over.</summary>
    public bool IsDue(DateTimeOffset now) => IsOn && EndsAt is { } end && end <= now;
}
