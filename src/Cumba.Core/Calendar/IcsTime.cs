using System.Globalization;

namespace Cumba.Core.Ics;

public enum IcsTimeKind
{
    /// <summary>A whole day (VALUE=DATE), the same day wherever you are.</summary>
    Date,
    /// <summary>A wall-clock time without a zone: the viewer's own time.</summary>
    Floating,
    /// <summary>A time ending in Z.</summary>
    Utc,
    /// <summary>A wall-clock time in a named zone (TZID).</summary>
    Zoned,
}

/// <summary>
/// A DTSTART-like value as written: the wall-clock time and how to read it. Recurrences are
/// worked out on the wall clock (a weekly 9:00 stays 9:00 across daylight saving) and only
/// then turned into an instant.
/// </summary>
public readonly record struct IcsTime(DateTime Wall, IcsTimeKind Kind, TimeZoneInfo? Zone = null)
{
    public bool IsDate => Kind == IcsTimeKind.Date;

    /// <summary>The same kind and zone at another wall-clock time.</summary>
    public IcsTime At(DateTime wall) => this with { Wall = wall };

    /// <summary>The instant this is; a date is its midnight in <paramref name="local"/>.</summary>
    public DateTimeOffset ToInstant(TimeZoneInfo local) => Kind switch
    {
        IcsTimeKind.Utc => new DateTimeOffset(DateTime.SpecifyKind(Wall, DateTimeKind.Unspecified), TimeSpan.Zero),
        IcsTimeKind.Zoned when Zone is not null => InZone(Wall, Zone),
        _ => InZone(Wall, local),
    };

    /// <summary>This value's wall clock for an instant, so a window can be compared on it.</summary>
    public DateTime WallFor(DateTimeOffset instant, TimeZoneInfo local) => Kind switch
    {
        IcsTimeKind.Utc => instant.UtcDateTime,
        IcsTimeKind.Zoned when Zone is not null => TimeZoneInfo.ConvertTime(instant, Zone).DateTime,
        _ => TimeZoneInfo.ConvertTime(instant, local).DateTime,
    };

    /// <summary>
    /// A wall-clock time in a zone. A time skipped by the clocks going forward moves past the
    /// gap; a time that happens twice takes the first (daylight) one, as RFC 5545 says.
    /// </summary>
    public static DateTimeOffset InZone(DateTime wall, TimeZoneInfo zone)
    {
        wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(wall))
        {
            wall = wall.AddHours(1);
        }
        var offset = zone.IsAmbiguousTime(wall) ? zone.GetAmbiguousTimeOffsets(wall).Max() : zone.GetUtcOffset(wall);
        // DateTimeOffset takes whole minutes only.
        offset = TimeSpan.FromMinutes(Math.Truncate(offset.TotalMinutes));
        return new DateTimeOffset(wall, offset);
    }

    /// <summary>
    /// Reads "20261130", "20261130T090000" or "20261130T090000Z" with the line's TZID and
    /// VALUE parameters; null when it isn't one of those.
    /// </summary>
    public static IcsTime? Parse(string value, string? tzid, bool dateOnly, IcsZones zones)
    {
        var text = value.Trim();
        if (dateOnly || text.Length == 8)
        {
            return DateTime.TryParseExact(text.Length >= 8 ? text[..8] : text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? new IcsTime(date, IcsTimeKind.Date)
                : null;
        }
        var utc = text.EndsWith('Z') || text.EndsWith('z');
        if (utc)
        {
            text = text[..^1];
        }
        string[] formats = ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"];
        if (!DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }
        if (utc)
        {
            return new IcsTime(time, IcsTimeKind.Utc);
        }
        if (tzid is { Length: > 0 } && zones.Resolve(tzid) is { } zone)
        {
            return zone.HasSameRules(TimeZoneInfo.Utc) ? new IcsTime(time, IcsTimeKind.Utc) : new IcsTime(time, IcsTimeKind.Zoned, zone);
        }
        return zones.Floating is { } floating
            ? new IcsTime(time, IcsTimeKind.Zoned, floating)
            : new IcsTime(time, IcsTimeKind.Floating);
    }

    /// <summary>Every value of a line that may hold several (EXDATE, RDATE), comma separated.</summary>
    public static List<IcsTime> ParseList(IcsProperty property, IcsZones zones)
    {
        var dateOnly = string.Equals(property.Parameter("VALUE"), "DATE", StringComparison.OrdinalIgnoreCase);
        var tzid = property.Parameter("TZID");
        var list = new List<IcsTime>();
        foreach (var part in property.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Parse(part, tzid, dateOnly, zones) is { } time)
            {
                list.Add(time);
            }
        }
        return list;
    }

    /// <summary>One time from a line (DTSTART, DTEND, RECURRENCE-ID).</summary>
    public static IcsTime? Parse(IcsProperty? property, IcsZones zones) =>
        property is null
            ? null
            : Parse(property.Value, property.Parameter("TZID"), string.Equals(property.Parameter("VALUE"), "DATE", StringComparison.OrdinalIgnoreCase), zones);

    /// <summary>"PT1H30M", "P1D", "-PT15M", "P2W"; null when it can't be read.</summary>
    public static TimeSpan? ParseDuration(string value)
    {
        var text = value.Trim().ToUpperInvariant();
        var negative = false;
        if (text.StartsWith('-') || text.StartsWith('+'))
        {
            negative = text[0] == '-';
            text = text[1..];
        }
        if (!text.StartsWith('P') || text.Length < 3)
        {
            return null;
        }
        var total = TimeSpan.Zero;
        var number = 0L;
        var digits = 0;
        var inTime = false;
        foreach (var c in text[1..])
        {
            if (char.IsAsciiDigit(c))
            {
                // Six digits at most, so weeks of days can't overflow a TimeSpan.
                if (++digits > 6)
                {
                    return null;
                }
                number = number * 10 + (c - '0');
                continue;
            }
            if (c == 'T')
            {
                if (digits > 0 || inTime)
                {
                    return null;
                }
                inTime = true;
                continue;
            }
            if (digits == 0)
            {
                return null;
            }
            TimeSpan? part = (c, inTime) switch
            {
                ('W', false) => TimeSpan.FromDays(7 * number),
                ('D', false) => TimeSpan.FromDays(number),
                ('H', true) => TimeSpan.FromHours(number),
                ('M', true) => TimeSpan.FromMinutes(number),
                ('S', true) => TimeSpan.FromSeconds(number),
                _ => null,
            };
            if (part is not { } add)
            {
                return null;
            }
            total += add;
            number = 0;
            digits = 0;
        }
        if (digits > 0)
        {
            return null;
        }
        return negative ? -total : total;
    }
}
