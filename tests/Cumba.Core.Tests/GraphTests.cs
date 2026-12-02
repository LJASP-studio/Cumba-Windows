using System.Text.Json;
using Cumba.Core.Graph;
using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

/// <summary>Graph's calendar, To Do and OneNote answers, in the shapes Microsoft's documentation shows.</summary>
public static class GraphTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");

    private static JsonElement Sample(string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "Graph", name)));
        return document.RootElement.Clone();
    }

    [Test]
    public static void CalendarsKeepTheirColors()
    {
        var calendars = GraphCalendar.Calendars(Sample("calendars.json"));
        Expect.Equal(3, calendars.Count);
        Expect.Equal(null, calendars[0].Color);
        Expect.Equal(new HexColor(0x61, 0xC1, 0x75), calendars[1].Color);
        // The calendar's own hex color wins over its named one.
        Expect.Equal(new HexColor(0xE7, 0x48, 0x56), calendars[2].Color);
    }

    [Test]
    public static void ABatchAsksEachCalendarInWindowsTimeZone()
    {
        var from = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.FromHours(3));
        var body = GraphCalendar.Batch([GraphCalendar.ViewPath("AAMk=", from, from.AddDays(2))], "Turkey Standard Time");
        using var document = JsonDocument.Parse(body);
        var request = document.RootElement.GetProperty("requests")[0];
        Expect.Equal("0", request.GetProperty("id").GetString());
        var url = request.GetProperty("url").GetString()!;
        Expect.True(url.StartsWith("/me/calendars/AAMk%3D/calendarView?startDateTime=2026-12-01T21%3A00%3A00Z", StringComparison.Ordinal), url);
        Expect.Equal("outlook.timezone=\"Turkey Standard Time\"", request.GetProperty("headers").GetProperty("Prefer").GetString());
        Expect.Throws<ArgumentException>(() => GraphCalendar.Batch(Enumerable.Repeat("/me", 21).ToList(), "UTC"));
    }

    [Test]
    public static void BatchAnswersCarryStatusAndRetryAfter()
    {
        var answers = GraphCalendar.BatchAnswers(Sample("batch-calendarview.json"));
        Expect.Equal(3, answers.Count);
        Expect.Equal(200, answers[0].Status);
        Expect.Equal(429, answers[1].Status);
        Expect.Equal(TimeSpan.FromSeconds(10), answers[1].RetryAfter);
    }

    [Test]
    public static void EventsAreReadInTheirZoneWithJoinLinksAndNoCancelledOnes()
    {
        var answers = GraphCalendar.BatchAnswers(Sample("batch-calendarview.json"));
        var red = new HexColor(0xE8, 0x67, 0x6B);
        var (events, next) = GraphCalendar.Events(answers[0].Body, red, Istanbul);
        Expect.Equal(2, events.Count);
        var review = events[0];
        Expect.Equal("Design review", review.Title);
        Expect.Equal(new DateTimeOffset(2026, 12, 2, 7, 0, 0, TimeSpan.Zero), review.Start.ToUniversalTime());
        Expect.Equal("teams.microsoft.com", review.MeetingUrl?.Host);
        Expect.Equal(red, review.Color);
        var holiday = events[1];
        Expect.True(holiday.IsAllDay);
        // An all-day event is the viewer's own day, whatever zone Graph wrote it in.
        Expect.Equal(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.FromHours(3)), holiday.Start);
        Expect.Equal(new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.FromHours(3)), holiday.End);
        Expect.Equal(null, holiday.Location);
        Expect.Equal("zoom.us", holiday.MeetingUrl?.Host);
        Expect.True(next is not null && next.Host == GraphUrls.Host);
        // A next page somewhere else than Graph is never followed.
        Expect.Equal(null, GraphCalendar.Events(answers[2].Body, null, Istanbul).Next);
    }

    [Test]
    public static void TodoListsLeaveOutFlaggedEmailAndPickTheDefault()
    {
        var lists = GraphTodo.Lists(Sample("todo-lists.json"));
        Expect.Equal(2, lists.Count);
        Expect.Equal("Tasks", GraphTodo.Pick(lists, null)?.Name);
        Expect.Equal("Groceries", GraphTodo.Pick(lists, "AAMkADIyAAAAADrJAAA=")?.Name);
        Expect.Equal("Tasks", GraphTodo.Pick(lists, "gone")?.Name);
    }

    [Test]
    public static void OpenTasksInTheMacsOrder()
    {
        var (items, _) = GraphTodo.Tasks(Sample("todo-tasks.json"));
        var sorted = GraphTodo.Sorted(items);
        Expect.Equal("Pay rent,Book flights,Water plants,Call the bank", string.Join(",", sorted.Select(i => i.Title)));
        Expect.True(sorted[0].IsOverdue(new DateOnly(2026, 12, 2)));
        Expect.False(sorted[1].IsOverdue(new DateOnly(2026, 12, 2)));
        Expect.Equal("{\"status\":\"completed\"}", GraphTodo.CompleteBody());
        Expect.Equal("{\"title\":\"Buy milk\"}", GraphTodo.NewBody("  Buy milk "));
        Expect.True(GraphTodo.TasksPath("A=").Contains("A%3D", StringComparison.Ordinal));
    }

    [Test]
    public static void NotePagesNewestFirstWithSafeLinks()
    {
        var pages = GraphNotes.Pages(Sample("onenote-pages.json"));
        Expect.Equal("Trip ideas,Shopping", string.Join(",", pages.Select(p => p.Title)));
        Expect.Equal(null, pages[0].ClientUrl);
        Expect.Equal(null, pages[0].WebUrl);
        Expect.Equal("onenote", pages[1].ClientUrl?.Scheme);
        Expect.Equal("https", pages[1].WebUrl?.Scheme);
        Expect.Equal("Milk, eggs and bread for the weekend.", GraphNotes.Preview(Sample("onenote-preview.json")));
    }

    [Test]
    public static void ANewPageTakesItsTitleFromTheFirstLineAndEscapesEverything()
    {
        var html = GraphNotes.NewPageHtml("Ideas <b>\nfirst & second\n<script>x</script>", new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(3)));
        Expect.True(html.Contains("<title>Ideas &lt;b&gt;</title>", StringComparison.Ordinal), html);
        Expect.True(html.Contains("<p>first &amp; second</p>", StringComparison.Ordinal), html);
        Expect.False(html.Contains("<script>", StringComparison.Ordinal), html);
        Expect.True(html.Contains("2026-12-02T09:00:00+03:00", StringComparison.Ordinal), html);
    }

    [Test]
    public static void ErrorsKeepGraphsCode()
    {
        var error = GraphJson.Error(400, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "Graph", "error-too-many-sections.json")));
        Expect.Equal("20266", error.Code);
        Expect.True(GraphNotes.TooManyCodes.Contains(error.Code!));
        Expect.True(GraphJson.Error(401, "not json").NeedsSignIn);
        Expect.True(GraphJson.Error(429, null, TimeSpan.FromSeconds(3)).IsThrottled);
    }
}
