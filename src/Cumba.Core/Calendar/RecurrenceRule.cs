using System.Globalization;

namespace Cumba.Core.Ics;

public enum Frequency
{
    Daily,
    Weekly,
    Monthly,
    Yearly,
}

/// <summary>A BYDAY entry: a weekday, with an ordinal for "the 2nd Monday" (2) or "the last Friday" (-1).</summary>
public readonly record struct WeekdayNum(int Ordinal, DayOfWeek Day);

/// <summary>
/// An RRULE: how an event repeats. Covers what calendars write for people: DAILY, WEEKLY,
/// MONTHLY and YEARLY with INTERVAL, COUNT, UNTIL, BYDAY (with ordinals), BYMONTHDAY,
/// BYMONTH, BYSETPOS and WKST. A rule with parts it doesn't follow (BYWEEKNO, BYYEARDAY,
/// BYHOUR, HOURLY, ...) keeps only the first occurrence rather than guess.
/// </summary>
public sealed partial class RecurrenceRule
{
    /// <summary>Periods (days, weeks, months, years) walked at most for one event and window.</summary>
    public const int MaxSteps = 50_000;

    public Frequency Frequency { get; init; }
    public int Interval { get; init; } = 1;
    public int? Count { get; init; }
    public IcsTime? Until { get; init; }
    public IReadOnlyList<WeekdayNum> ByDay { get; init; } = [];
    public IReadOnlyList<int> ByMonthDay { get; init; } = [];
    public IReadOnlyList<int> ByMonth { get; init; } = [];
    public IReadOnlyList<int> BySetPos { get; init; } = [];
    public DayOfWeek WeekStart { get; init; } = DayOfWeek.Monday;
    public bool IsSupported { get; init; } = true;

    /// <summary>Reads "FREQ=WEEKLY;BYDAY=MO,WE;UNTIL=20261231T235959Z"; null without a FREQ.</summary>
    public static RecurrenceRule? Parse(string value, IcsZones zones)
    {
        Frequency? frequency = null;
        var supported = true;
        var interval = 1;
        int? count = null;
        IcsTime? until = null;
        var byDay = new List<WeekdayNum>();
        var byMonthDay = new List<int>();
        var byMonth = new List<int>();
        var bySetPos = new List<int>();
        var weekStart = DayOfWeek.Monday;
        var hasFrequency = false;
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }
            var key = part[..equals].Trim().ToUpperInvariant();
            var text = part[(equals + 1)..].Trim();
            switch (key)
            {
                case "FREQ":
                    hasFrequency = true;
                    frequency = text.ToUpperInvariant() switch
                    {
                        "DAILY" => Frequency.Daily,
                        "WEEKLY" => Frequency.Weekly,
                        "MONTHLY" => Frequency.Monthly,
                        "YEARLY" => Frequency.Yearly,
                        _ => null,
                    };
                    supported &= frequency is not null;
                    break;
                case "INTERVAL":
                    if (Int(text) is { } i && i >= 1)
                    {
                        interval = Math.Min(i, 10_000);
                    }
                    break;
                case "COUNT":
                    if (Int(text) is { } c && c >= 1)
                    {
                        count = Math.Min(c, 100_000);
                    }
                    break;
                case "UNTIL":
                    until = IcsTime.Parse(text, null, dateOnly: false, zones);
                    break;
                case "BYDAY":
                    foreach (var item in Items(text))
                    {
                        if (Weekday(item) is { } day)
                        {
                            byDay.Add(day);
                        }
                        else
                        {
                            supported = false;
                        }
                    }
                    break;
                case "BYMONTHDAY":
                    supported &= Numbers(text, byMonthDay, -31, 31);
                    break;
                case "BYMONTH":
                    supported &= Numbers(text, byMonth, 1, 12);
                    break;
                case "BYSETPOS":
                    supported &= Numbers(text, bySetPos, -366, 366);
                    break;
                case "WKST":
                    if (Day(text) is { } start)
                    {
                        weekStart = start;
                    }
                    break;
                case "BYWEEKNO" or "BYYEARDAY" or "BYHOUR" or "BYMINUTE" or "BYSECOND":
                    supported = false;
                    break;
            }
        }
        if (!hasFrequency)
        {
            return null;
        }
        return new RecurrenceRule
        {
            Frequency = frequency ?? Frequency.Daily,
            Interval = interval,
            Count = count,
            Until = until,
            ByDay = byDay,
            ByMonthDay = byMonthDay,
            ByMonth = byMonth,
            BySetPos = bySetPos,
            WeekStart = weekStart,
            IsSupported = supported,
        };
    }

    /// <summary>
    /// Wall-clock starts in order: DTSTART first (it always counts), then the rule's, until
    /// COUNT runs out, <paramref name="pastUntil"/> says a start is after UNTIL, or the step
    /// limit. Without COUNT it jumps close to <paramref name="skipTo"/> instead of walking
    /// there. The caller stops reading once it's past its window.
    /// </summary>
    public IEnumerable<DateTime> Starts(DateTime start, DateTime? skipTo, Func<DateTime, bool> pastUntil)
    {
        yield return start;
        if (!IsSupported)
        {
            yield break;
        }
        var produced = 1;
        var time = start.TimeOfDay;
        long first = 0;
        if (Count is null && skipTo is { } target && target > start)
        {
            first = Math.Max(0, PeriodIndex(start, target) - 1);
        }
        for (var period = first; period < first + MaxSteps; period++)
        {
            if (Dates(start, period) is not { } dates)
            {
                yield break;
            }
            foreach (var date in dates)
            {
                var wall = date + time;
                if (wall <= start)
                {
                    continue;
                }
                if (pastUntil(wall) || (Count is { } count && produced >= count))
                {
                    yield break;
                }
                produced++;
                yield return wall;
            }
        }
    }

    private static int? Int(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static IEnumerable<string> Items(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Adds every number in range; false when one isn't a number or is out of range.</summary>
    private static bool Numbers(string text, List<int> into, int min, int max)
    {
        var ok = true;
        foreach (var item in Items(text))
        {
            if (Int(item) is { } n && n >= min && n <= max && n != 0)
            {
                into.Add(n);
            }
            else
            {
                ok = false;
            }
        }
        return ok;
    }

    private static WeekdayNum? Weekday(string item)
    {
        if (item.Length < 2 || Day(item[^2..]) is not { } day)
        {
            return null;
        }
        var prefix = item[..^2];
        if (prefix.Length == 0)
        {
            return new WeekdayNum(0, day);
        }
        return Int(prefix) is { } ordinal && ordinal != 0 && Math.Abs(ordinal) <= 53 ? new WeekdayNum(ordinal, day) : null;
    }

    private static DayOfWeek? Day(string code) => code.ToUpperInvariant() switch
    {
        "SU" => DayOfWeek.Sunday,
        "MO" => DayOfWeek.Monday,
        "TU" => DayOfWeek.Tuesday,
        "WE" => DayOfWeek.Wednesday,
        "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday,
        "SA" => DayOfWeek.Saturday,
        _ => null,
    };
}
