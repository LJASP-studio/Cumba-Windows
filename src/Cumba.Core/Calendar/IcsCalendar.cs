using Cumba.Core.Themes;

namespace Cumba.Core.Ics;

/// <summary>One VEVENT as read: a single event, a repeating one, or a changed instance of one.</summary>
public sealed class IcsEvent
{
    public required string Uid { get; init; }
    public string Title { get; init; } = "";
    public string? Location { get; init; }
    public string? Notes { get; init; }
    public Uri? MeetingUrl { get; init; }
    public required IcsTime Start { get; init; }
    public IcsTime? End { get; init; }
    public TimeSpan? Duration { get; init; }
    public RecurrenceRule? Rule { get; init; }
    public IReadOnlyList<IcsTime> ExDates { get; init; } = [];
    public IReadOnlyList<IcsTime> RDates { get; init; } = [];
    /// <summary>Set on a changed instance of a repeating event: the start it replaces.</summary>
    public IcsTime? RecurrenceId { get; init; }
    public bool IsCancelled { get; init; }
    public int Sequence { get; init; }

    public bool IsRecurring => Rule is not null || RDates.Count > 0;
}

/// <summary>One event as the widget shows it, at its real start and end, in its calendar's color.</summary>
public sealed record CalendarOccurrence(
    string Id,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool IsAllDay,
    string? Location,
    string? Notes,
    Uri? MeetingUrl,
    HexColor? Color = null);

/// <summary>
/// A calendar read from an ICS feed (Outlook.com's published calendar, Google's secret
/// address): its events, grouped by UID so changed and cancelled instances replace the
/// ones they stand for. Immutable once read, so it can be asked from any thread.
/// </summary>
public sealed partial class IcsCalendar
{
    /// <summary>VEVENTs read at most; a larger feed keeps the first ones.</summary>
    public const int MaxEvents = 20_000;
    /// <summary>Occurrences one window returns at most.</summary>
    public const int MaxOccurrences = 300;
    /// <summary>Occurrences one event adds to a window at most.</summary>
    private const int MaxPerEvent = 64;

    private readonly List<Series> series;

    private IcsCalendar(string? name, HexColor? color, List<Series> series)
    {
        Name = name;
        Color = color;
        this.series = series;
    }

    /// <summary>X-WR-CALNAME, when the feed names itself.</summary>
    public string? Name { get; }

    /// <summary>The feed's own color (X-APPLE-CALENDAR-COLOR or a hex COLOR), if any.</summary>
    public HexColor? Color { get; }

    /// <summary>Events kept after reading, repeating ones once.</summary>
    public int EventCount => series.Sum(s => (s.Master is null ? 0 : 1) + s.Overrides.Count);

    /// <summary>
    /// Reads a feed. Single events that ended before <paramref name="keepFrom"/> are left
    /// out, so a calendar with years of history stays small in memory.
    /// </summary>
    public static IcsCalendar Parse(string text, DateTimeOffset? keepFrom = null, TimeZoneInfo? local = null)
    {
        local ??= TimeZoneInfo.Local;
        var roots = IcsReader.Read(text);
        var calendar = roots.FirstOrDefault(c => c.Name == "VCALENDAR");
        var zones = new IcsZones(calendar);
        var components = calendar?.Children ?? roots;
        var byUid = new Dictionary<string, Series>(StringComparer.Ordinal);
        var order = new List<Series>();
        var read = 0;
        foreach (var component in components.Where(c => c.Name == "VEVENT"))
        {
            if (++read > MaxEvents)
            {
                break;
            }
            if (ReadEvent(component, zones, read) is not { } e || (keepFrom is { } from && EndsBefore(e, from, local)))
            {
                continue;
            }
            if (!byUid.TryGetValue(e.Uid, out var group))
            {
                group = new Series();
                byUid[e.Uid] = group;
                order.Add(group);
            }
            if (e.RecurrenceId is null)
            {
                // A feed that lists one event twice: the newer version wins.
                if (group.Master is null || e.Sequence >= group.Master.Sequence)
                {
                    group.Master = e;
                }
            }
            else
            {
                group.Overrides.Add(e);
            }
        }
        var name = calendar?.First("X-WR-CALNAME") is { } calName ? Clean(IcsReader.Unescape(calName.Value), 80, keepLines: false) : null;
        var color = HexColor.Parse(calendar?.First("X-APPLE-CALENDAR-COLOR")?.Value?.Trim())
            ?? HexColor.Parse(calendar?.First("COLOR")?.Value?.Trim() is { Length: 7 } hex && hex[0] == '#' ? hex : null);
        return new IcsCalendar(string.IsNullOrEmpty(name) ? null : name, color, order);
    }

    /// <summary>
    /// Every occurrence that overlaps [from, to), sorted by start. All-day events cover their
    /// days in <paramref name="local"/>; a timed event without length counts at its start.
    /// </summary>
    public IReadOnlyList<CalendarOccurrence> Occurrences(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local)
    {
        var found = new List<CalendarOccurrence>();
        foreach (var group in series)
        {
            var master = group.Master;
            if (master?.IsCancelled == true)
            {
                continue;
            }
            if (master is not null)
            {
                AddSeries(master, group.Overrides, from, to, local, found);
            }
            foreach (var changed in group.Overrides)
            {
                if (!changed.IsCancelled && Occurrence(changed, changed.Start.Wall, local) is { } single && Overlaps(single, from, to))
                {
                    found.Add(single);
                }
            }
        }
        return found
            .OrderBy(o => o.Start)
            .ThenBy(o => o.IsAllDay ? 0 : 1)
            .ThenBy(o => o.Title, StringComparer.CurrentCulture)
            .Take(MaxOccurrences)
            .ToList();
    }

    private static void AddSeries(
        IcsEvent master, List<IcsEvent> overrides, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local, List<CalendarOccurrence> found)
    {
        if (!master.IsRecurring)
        {
            if (Occurrence(master, master.Start.Wall, local) is { } single && Overlaps(single, from, to))
            {
                found.Add(single);
            }
            return;
        }
        var replaced = new Keys(overrides.Select(o => o.RecurrenceId).OfType<IcsTime>(), local);
        var excluded = new Keys(master.ExDates, local);
        var added = 0;
        foreach (var wall in Starts(master, from, to, local))
        {
            if (Occurrence(master, wall, local) is not { } occurrence)
            {
                continue;
            }
            if (occurrence.Start >= to)
            {
                break;
            }
            if (!Overlaps(occurrence, from, to) || excluded.Contains(master.Start.At(wall), local) || replaced.Contains(master.Start.At(wall), local))
            {
                continue;
            }
            found.Add(occurrence);
            if (++added >= MaxPerEvent)
            {
                break;
            }
        }
    }

    /// <summary>The series' wall-clock starts near the window: the rule's, plus RDATEs, in order.</summary>
    private static IEnumerable<DateTime> Starts(IcsEvent master, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local)
    {
        var length = Length(master, local);
        var skipTo = master.Start.WallFor(from - length, local).AddDays(-1);
        IEnumerable<DateTime> ruled;
        if (master.Rule is { } rule)
        {
            Func<DateTime, bool> pastUntil = _ => false;
            if (rule.Until is { } until)
            {
                if (until.IsDate)
                {
                    pastUntil = wall => wall.Date > until.Wall.Date;
                }
                else
                {
                    var last = until.ToInstant(local);
                    pastUntil = wall => master.Start.At(wall).ToInstant(local) > last;
                }
            }
            ruled = rule.Starts(master.Start.Wall, skipTo, pastUntil);
        }
        else
        {
            ruled = [master.Start.Wall];
        }
        if (master.RDates.Count == 0)
        {
            return ruled;
        }
        // RDATEs in the series' own wall clock, merged with the window's ruled starts.
        var end = master.Start.WallFor(to, local).AddDays(1);
        var extra = master.RDates.Select(r => SeriesWall(master.Start, r, local));
        return ruled.TakeWhile(w => w <= end).Concat(extra).Distinct().Order();
    }

    /// <summary>An RDATE on the series' wall clock: a date gets the series' time of day, another zone is converted.</summary>
    private static DateTime SeriesWall(IcsTime start, IcsTime value, TimeZoneInfo local)
    {
        if (start.IsDate)
        {
            return value.IsDate ? value.Wall.Date : start.WallFor(value.ToInstant(local), local).Date;
        }
        if (value.IsDate)
        {
            return value.Wall.Date + start.Wall.TimeOfDay;
        }
        return value.Kind == start.Kind && value.Zone == start.Zone ? value.Wall : start.WallFor(value.ToInstant(local), local);
    }
}
