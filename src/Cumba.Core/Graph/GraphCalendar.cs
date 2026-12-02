using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Ics;
using Cumba.Core.Themes;

namespace Cumba.Core.Graph;

/// <summary>One of the account's Outlook calendars and the color it's shown in.</summary>
public sealed record GraphCalendarInfo(string Id, string Name, HexColor? Color);

/// <summary>One answer of a $batch request.</summary>
public sealed record GraphBatchAnswer(string Id, int Status, JsonElement Body, TimeSpan? RetryAfter);

/// <summary>
/// The Outlook calendar through Microsoft Graph (Calendars.Read): every calendar of the
/// account with its color, and the events of a time window from all of them in one $batch
/// request, repeating ones opened by the server (calendarView), in Windows' time zone.
/// </summary>
public static class GraphCalendar
{
    /// <summary>Requests one $batch may hold.</summary>
    public const int BatchLimit = 20;

    public const string CalendarsPath = "/me/calendars?$select=id,name,color,hexColor&$top=100";

    private const string EventFields = "id,subject,start,end,isAllDay,isCancelled,location,bodyPreview,onlineMeeting,onlineMeetingUrl";

    public static IReadOnlyList<GraphCalendarInfo> Calendars(JsonElement root) =>
        GraphJson.Page(root).Items
            .Select(c => GraphJson.String(c, "id") is { Length: > 0 } id
                ? new GraphCalendarInfo(id, GraphJson.String(c, "name") ?? "", ColorOf(GraphJson.String(c, "hexColor"), GraphJson.String(c, "color")))
                : null)
            .OfType<GraphCalendarInfo>()
            .ToList();

    /// <summary>
    /// The calendar's own hex color, or else one for Outlook's named colors ("lightBlue"…),
    /// bright enough for the dark notch; "auto" leaves it to the widget.
    /// </summary>
    public static HexColor? ColorOf(string? hexColor, string? color) => HexColor.Parse(hexColor) ?? color switch
    {
        "lightBlue" => new HexColor(0x5A, 0xA9, 0xE6),
        "lightGreen" => new HexColor(0x61, 0xC1, 0x75),
        "lightOrange" => new HexColor(0xF2, 0xA4, 0x5C),
        "lightGray" => new HexColor(0xA7, 0xA7, 0xA7),
        "lightYellow" => new HexColor(0xE8, 0xCF, 0x5A),
        "lightTeal" => new HexColor(0x4F, 0xC3, 0xC1),
        "lightPink" => new HexColor(0xEB, 0x7D, 0xB3),
        "lightBrown" => new HexColor(0xB5, 0x8C, 0x6B),
        "lightRed" => new HexColor(0xE8, 0x67, 0x6B),
        _ => null,
    };

    /// <summary>The relative address of one calendar's events in a window.</summary>
    public static string ViewPath(string calendarId, DateTimeOffset from, DateTimeOffset to) =>
        string.Create(CultureInfo.InvariantCulture,
            $"/me/calendars/{Uri.EscapeDataString(calendarId)}/calendarView?startDateTime={Uri.EscapeDataString(from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))}&endDateTime={Uri.EscapeDataString(to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))}&$select={EventFields}&$orderby=start/dateTime&$top=100");

    /// <summary>The Prefer header that has Graph write times in this Windows time zone ("Turkey Standard Time").</summary>
    public static string PreferZone(string windowsZone) => $"outlook.timezone=\"{windowsZone.Replace("\"", "", StringComparison.Ordinal)}\"";

    /// <summary>
    /// A $batch body asking these relative addresses, each with the time zone header when one
    /// is given (calendars; OneNote's previews need none); ids are their indexes.
    /// </summary>
    public static string Batch(IReadOnlyList<string> paths, string? windowsZone)
    {
        if (paths.Count > BatchLimit)
        {
            throw new ArgumentException($"at most {BatchLimit} requests in a batch", nameof(paths));
        }
        var requests = new JsonArray();
        for (var i = 0; i < paths.Count; i++)
        {
            var request = new JsonObject
            {
                ["id"] = i.ToString(CultureInfo.InvariantCulture),
                ["method"] = "GET",
                ["url"] = paths[i],
            };
            if (windowsZone is not null)
            {
                request["headers"] = new JsonObject { ["Prefer"] = PreferZone(windowsZone) };
            }
            requests.Add(request);
        }
        return new JsonObject { ["requests"] = requests }.ToJsonString();
    }

    public static IReadOnlyList<GraphBatchAnswer> BatchAnswers(JsonElement root)
    {
        if (!root.TryGetProperty("responses", out var responses) || responses.ValueKind != JsonValueKind.Array)
        {
            return [];
        }
        var answers = new List<GraphBatchAnswer>();
        foreach (var answer in responses.EnumerateArray())
        {
            if (GraphJson.String(answer, "id") is not { } id || !answer.TryGetProperty("status", out var status) || !status.TryGetInt32(out var code))
            {
                continue;
            }
            TimeSpan? retry = null;
            if (GraphJson.Object(answer, "headers") is { } headers && GraphJson.String(headers, "Retry-After") is { } seconds
                && int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var wait))
            {
                retry = TimeSpan.FromSeconds(wait);
            }
            var body = answer.TryGetProperty("body", out var b) ? b.Clone() : default;
            answers.Add(new GraphBatchAnswer(id, code, body, retry));
        }
        return answers;
    }

    /// <summary>
    /// One page of a calendarView: its events (cancelled ones left out, as the ICS feed does)
    /// and the next page's address.
    /// </summary>
    public static (IReadOnlyList<CalendarOccurrence> Events, Uri? Next) Events(JsonElement root, HexColor? color, TimeZoneInfo local)
    {
        var (items, next) = GraphJson.Page(root);
        var events = new List<CalendarOccurrence>();
        foreach (var item in items)
        {
            if (GraphJson.Bool(item, "isCancelled") || GraphJson.String(item, "id") is not { Length: > 0 } id)
            {
                continue;
            }
            var start = Moment(GraphJson.Object(item, "start"), local);
            var end = Moment(GraphJson.Object(item, "end"), local);
            if (start is null)
            {
                continue;
            }
            var allDay = GraphJson.Bool(item, "isAllDay");
            if (allDay)
            {
                // An all-day event is a date: the viewer's own midnights.
                start = AtMidnight(GraphJson.Wall(GraphJson.Object(item, "start")), local) ?? start;
                end = AtMidnight(GraphJson.Wall(GraphJson.Object(item, "end")), local) ?? end;
            }
            var location = GraphJson.Object(item, "location") is { } place ? GraphJson.String(place, "displayName") : null;
            var notes = GraphJson.String(item, "bodyPreview");
            var join = GraphJson.Object(item, "onlineMeeting") is { } meeting ? GraphJson.String(meeting, "joinUrl") : null;
            events.Add(new CalendarOccurrence(
                id,
                IcsCalendar.Clean(GraphJson.String(item, "subject"), 200, keepLines: false) ?? "",
                start.Value,
                end is { } e && e >= start.Value ? e : start.Value,
                allDay,
                IcsCalendar.Clean(location, 120, keepLines: false),
                IcsCalendar.Clean(notes, 300, keepLines: true),
                MeetingLink.Find([join, GraphJson.String(item, "onlineMeetingUrl")], [location, notes]),
                color));
        }
        return (events, next);
    }

    /// <summary>A dateTimeTimeZone as an instant: its wall clock in its own zone, or in the viewer's.</summary>
    private static DateTimeOffset? Moment(JsonElement? value, TimeZoneInfo local)
    {
        if (GraphJson.Wall(value) is not { } wall)
        {
            return null;
        }
        var zone = value is { } v && GraphJson.String(v, "timeZone") is { } name ? Zone(name) ?? local : local;
        return IcsTime.InZone(wall, zone);
    }

    private static DateTimeOffset? AtMidnight(DateTime? wall, TimeZoneInfo local) =>
        wall is { } w ? IcsTime.InZone(w.Date, local) : null;

    private static TimeZoneInfo? Zone(string name)
    {
        if (name.Equals("UTC", StringComparison.OrdinalIgnoreCase))
        {
            return TimeZoneInfo.Utc;
        }
        return TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) ? zone : null;
    }
}
