namespace Cumba.Core.Ics;

/// <summary>
/// Finds the time zone a TZID names. Outlook writes Windows names ("Turkey Standard Time"),
/// Google IANA names ("Europe/Istanbul"); .NET knows both. Others write a path ending in an
/// IANA name, a display name, or only the VTIMEZONE block, whose standard offset is the last
/// resort (without daylight saving).
/// </summary>
public sealed class IcsZones
{
    private readonly Dictionary<string, TimeZoneInfo?> found = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IcsComponent> definitions = new(StringComparer.Ordinal);

    /// <param name="calendar">The VCALENDAR, for its VTIMEZONE blocks and X-WR-TIMEZONE.</param>
    public IcsZones(IcsComponent? calendar = null)
    {
        if (calendar is null)
        {
            return;
        }
        foreach (var zone in calendar.Children.Where(c => c.Name == "VTIMEZONE"))
        {
            if (zone.First("TZID")?.Value.Trim() is { Length: > 0 } id)
            {
                definitions.TryAdd(id, zone);
            }
        }
        // Google's calendar-wide zone: times without one are meant in it.
        if (calendar.First("X-WR-TIMEZONE")?.Value.Trim() is { Length: > 0 } wide)
        {
            Floating = Resolve(wide);
        }
    }

    /// <summary>The zone for times without one, when the calendar names it; otherwise the viewer's.</summary>
    public TimeZoneInfo? Floating { get; }

    public TimeZoneInfo? Resolve(string tzid)
    {
        var id = tzid.Trim().Trim('"');
        if (found.TryGetValue(id, out var cached))
        {
            return cached;
        }
        var zone = Find(id);
        found[id] = zone;
        return zone;
    }

    private TimeZoneInfo? Find(string id)
    {
        if (SystemZone(id) is { } direct)
        {
            return direct;
        }
        // "/mozilla.org/20050126_1/Europe/Istanbul" or "/citadel.org/.../America/Argentina/Buenos_Aires".
        var parts = id.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var take = Math.Min(3, parts.Length - 1); take >= 2; take--)
        {
            if (SystemZone(string.Join('/', parts[^take..])) is { } tail)
            {
                return tail;
            }
        }
        definitions.TryGetValue(id, out var definition);
        if (definition?.First("X-LIC-LOCATION")?.Value.Trim() is { Length: > 0 } location && SystemZone(location) is { } licensed)
        {
            return licensed;
        }
        // "(UTC+01:00) Amsterdam, Berlin, ..." as Windows names its zones.
        if (id.StartsWith('(') && TimeZoneInfo.GetSystemTimeZones().FirstOrDefault(z => z.DisplayName == id) is { } shown)
        {
            return shown;
        }
        return definition is null ? null : FixedOffset(id, definition);
    }

    /// <summary>The VTIMEZONE's standard offset as a zone without daylight saving.</summary>
    private static TimeZoneInfo? FixedOffset(string id, IcsComponent definition)
    {
        var standard = definition.Children.FirstOrDefault(c => c.Name == "STANDARD")
            ?? definition.Children.FirstOrDefault(c => c.Name == "DAYLIGHT");
        if (standard?.First("TZOFFSETTO")?.Value is not { } text || ParseOffset(text) is not { } offset)
        {
            return null;
        }
        try
        {
            var name = id.Length > 64 ? id[..64] : id;
            return TimeZoneInfo.CreateCustomTimeZone(name, offset, name, name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>"+0300", "-0530", "+013045"; null when it isn't an offset.</summary>
    public static TimeSpan? ParseOffset(string text)
    {
        var t = text.Trim();
        if (t.Length is not (5 or 7) || (t[0] != '+' && t[0] != '-') || !t[1..].All(char.IsAsciiDigit))
        {
            return null;
        }
        var hours = int.Parse(t.AsSpan(1, 2), System.Globalization.CultureInfo.InvariantCulture);
        var minutes = int.Parse(t.AsSpan(3, 2), System.Globalization.CultureInfo.InvariantCulture);
        if (hours > 14 || minutes > 59)
        {
            return null;
        }
        var offset = new TimeSpan(hours, minutes, 0);
        return t[0] == '-' ? -offset : offset;
    }

    private static TimeZoneInfo? SystemZone(string id)
    {
        if (id.Length is 0 or > 128)
        {
            return null;
        }
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException
            or System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
