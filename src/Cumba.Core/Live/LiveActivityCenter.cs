namespace Cumba.Core.Live;

/// <summary>
/// What a live activity beside the closed notch is about; a higher value wins when several are
/// active at once. The order is the Mac app's.
/// </summary>
public enum LivePriority
{
    Media,
    /// <summary>Stays while the battery is low, above music but below anything that comes and goes.</summary>
    LowBattery,
    KeepAwake,
    TimerRunning,
    Battery,
    Script,
    Calendar,
    /// <summary>The ring of an agent at work, below its notices.</summary>
    ClaudeWorking,
    ClaudeStatus,
    Privacy,
    TimerFinished,
    /// <summary>A volume or brightness change, shown briefly.</summary>
    Volume,
    ClaudePermission,
}

/// <summary>One active live activity: who showed it, how important it is, and until when.</summary>
public sealed record LiveEntry(string Id, LivePriority Priority, DateTimeOffset StartedAt, DateTimeOffset? EndsAt);

/// <summary>
/// Collects the live activities that widgets and services show and picks the one beside the
/// notch: the highest priority, among equals the most recent. It doesn't know the time; the
/// caller passes it in and wakes up once at <see cref="NextChange"/>, so nothing polls.
/// </summary>
public sealed class LiveActivityCenter
{
    private readonly Dictionary<string, LiveEntry> entries = [];

    /// <summary>Shows or replaces an activity; with a duration it goes away by itself.</summary>
    public LiveEntry Show(string id, LivePriority priority, DateTimeOffset now, TimeSpan? duration = null)
    {
        var entry = new LiveEntry(id, priority, now, duration is { } d ? now + d : null);
        entries[id] = entry;
        return entry;
    }

    /// <summary>Removes an activity; false when it wasn't there.</summary>
    public bool Dismiss(string id) => entries.Remove(id);

    public bool Contains(string id, DateTimeOffset now) => entries.TryGetValue(id, out var e) && !Ended(e, now);

    /// <summary>The activity to show now, after dropping the ones whose time ran out.</summary>
    public LiveEntry? Current(DateTimeOffset now)
    {
        foreach (var ended in entries.Values.Where(e => Ended(e, now)).ToList())
        {
            entries.Remove(ended.Id);
        }
        return entries.Values
            .OrderByDescending(e => e.Priority)
            .ThenByDescending(e => e.StartedAt)
            .FirstOrDefault();
    }

    /// <summary>When the next timed activity ends, so the caller can look again once then.</summary>
    public DateTimeOffset? NextChange(DateTimeOffset now) =>
        entries.Values.Where(e => e.EndsAt > now).Select(e => e.EndsAt).Min();

    private static bool Ended(LiveEntry entry, DateTimeOffset now) => entry.EndsAt is { } end && end <= now;
}
