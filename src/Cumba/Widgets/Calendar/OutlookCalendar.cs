using System.Text.Json;
using Cumba.Account;
using Cumba.Core.Graph;
using Cumba.Core.Ics;
using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>
/// The Outlook calendar of the connected Microsoft account, through Graph: every calendar in
/// its own color, a window of their events at a time (repeating ones opened by the server),
/// in memory only. Windows outside the loaded ones are read when the widget shows them.
/// </summary>
internal sealed class OutlookCalendar
{
    private static readonly string[] Scopes = [GraphApp.Scopes.Calendar];

    private readonly List<(DateTimeOffset From, DateTimeOffset To, IReadOnlyList<CalendarOccurrence> Events)> windows = [];

    /// <summary>The account's calendars as last read.</summary>
    public IReadOnlyList<GraphCalendarInfo> Calendars { get; private set; } = [];

    public bool Covers(DateTimeOffset from, DateTimeOffset to) => windows.Any(w => w.From <= from && w.To >= to);

    /// <summary>The events in a window from what's loaded; only call when <see cref="Covers"/> says so.</summary>
    public IEnumerable<CalendarOccurrence> Events(DateTimeOffset from, DateTimeOffset to) =>
        CalendarDays.In(windows.Where(w => w.From < to && w.To > from).SelectMany(w => w.Events).DistinctBy(e => e.Id), from, to);

    /// <summary>Forgets what's loaded, so the next read starts again (a refresh, a disconnect).</summary>
    public void Clear()
    {
        windows.Clear();
        Calendars = [];
    }

    /// <summary>Reads every calendar's events in a window and keeps them; GraphException when Graph refuses.</summary>
    public async Task LoadAsync(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local, CancellationToken cancel = default)
    {
        if (Calendars.Count == 0)
        {
            var calendars = new List<GraphCalendarInfo>();
            string? next = GraphCalendar.CalendarsPath;
            while (next is not null && calendars.Count < 200)
            {
                var page = await GraphClient.GetAsync(next, Scopes, cancel);
                calendars.AddRange(GraphCalendar.Calendars(page));
                next = GraphJson.NextLink(page)?.AbsoluteUri;
            }
            Calendars = calendars;
        }
        var events = new List<CalendarOccurrence>();
        foreach (var chunk in Calendars.Chunk(GraphCalendar.BatchLimit))
        {
            var paths = chunk.Select(c => GraphCalendar.ViewPath(c.Id, from, to)).ToList();
            var answer = await GraphClient.SendJsonAsync(HttpMethod.Post, "/$batch", GraphCalendar.Batch(paths, local.Id), Scopes, cancel);
            foreach (var reply in GraphCalendar.BatchAnswers(answer))
            {
                if (!int.TryParse(reply.Id, out var index) || index < 0 || index >= chunk.Length)
                {
                    continue;
                }
                if (reply.Status is 429 or 503)
                {
                    throw new GraphException(reply.Status, "throttled", reply.RetryAfter);
                }
                if (reply.Status != 200)
                {
                    // A calendar shared with the account can refuse; the others still show.
                    Log.Write($"outlook calendar {index} answered {reply.Status}");
                    continue;
                }
                await ReadPagesAsync(reply.Body, chunk[index].Color, local, events, cancel);
            }
        }
        windows.RemoveAll(w => w.From >= from && w.To <= to);
        windows.Add((from, to, events));
        Log.Write($"outlook calendar read: {Calendars.Count} calendars, {events.Count} events");
    }

    private static async Task ReadPagesAsync(JsonElement first, Core.Themes.HexColor? color, TimeZoneInfo local, List<CalendarOccurrence> into, CancellationToken cancel)
    {
        var (events, next) = GraphCalendar.Events(first, color, local);
        into.AddRange(events);
        // A busy calendar takes a few pages; a window never needs more than these.
        for (var page = 0; next is not null && page < 20; page++)
        {
            var body = await GraphClient.GetAsync(next.AbsoluteUri, Scopes, cancel);
            (events, next) = GraphCalendar.Events(body, color, local);
            into.AddRange(events);
        }
    }
}
