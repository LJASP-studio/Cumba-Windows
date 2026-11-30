using Cumba.Core.Ics;

namespace Cumba.Core.Tests;

public static class CalendarTests
{
    /// <summary>The viewer's zone in these tests: three hours ahead of UTC all year, like Türkiye.</summary>
    private static readonly TimeZoneInfo Local = TimeZoneInfo.CreateCustomTimeZone("Test+3", TimeSpan.FromHours(3), "Test", "Test");

    private static readonly TimeSpan Plus3 = TimeSpan.FromHours(3);

    private static string Feed(params string[] events) =>
        string.Join("\r\n", ["BEGIN:VCALENDAR", "VERSION:2.0", "X-WR-CALNAME:Work", .. events, "END:VCALENDAR", ""]);

    private static string Event(params string[] lines) =>
        string.Join("\r\n", ["BEGIN:VEVENT", .. lines, "END:VEVENT"]);

    private static IReadOnlyList<CalendarOccurrence> Between(string feed, DateTimeOffset from, DateTimeOffset to) =>
        IcsCalendar.Parse(feed, local: Local).Occurrences(from, to, Local);

    private static DateTimeOffset At(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, Plus3);

    private static List<DateOnly> Days(IEnumerable<CalendarOccurrence> events) =>
        events.Select(e => DateOnly.FromDateTime(e.Start.ToOffset(Plus3).DateTime)).ToList();

    [Test]
    public static void UnfoldsLinesAndReadsEscapes()
    {
        var lines = IcsReader.Unfold("SUMMARY:Planning for the\r\n  next quarter\r\nX:1\n\tcontinued\rY:2").ToList();
        Expect.SequenceEqual(["SUMMARY:Planning for the next quarter", "X:1continued", "Y:2"], lines);
        Expect.Equal("a,b;c\\d\nE", IcsReader.Unescape(@"a\,b\;c\\d\nE"));
    }

    [Test]
    public static void ReadsQuotedParameters()
    {
        var line = IcsReader.ParseLine("ATTENDEE;CN=\"Doe: Jane; PhD\";ROLE=REQ-PARTICIPANT:mailto:jane@example.org");
        Expect.Equal("ATTENDEE", line?.Name);
        Expect.Equal("Doe: Jane; PhD", line?.Parameter("cn"));
        Expect.Equal("mailto:jane@example.org", line?.Value);
        Expect.Equal<IcsProperty?>(null, IcsReader.ParseLine("no colon here"));
    }

    [Test]
    public static void ReadsAnOutlookEventWithAWindowsZoneAndATeamsLink()
    {
        var feed = Feed(Event(
            "UID:a",
            "DTSTART;TZID=Turkey Standard Time:20261130T090000",
            "DTEND;TZID=Turkey Standard Time:20261130T100000",
            "SUMMARY:Stand\\, up",
            "DESCRIPTION:Line one\\nJoin the meeting now<https://teams.microsoft.com/l/meetup-join/19%3a",
            " abc>",
            "BEGIN:VALARM",
            "DESCRIPTION:Reminder",
            "END:VALARM"));
        var calendar = IcsCalendar.Parse(feed, local: Local);
        Expect.Equal("Work", calendar.Name);
        var events = calendar.Occurrences(At(2026, 11, 30), At(2026, 12, 1), Local);
        Expect.Equal(1, events.Count);
        var e = events[0];
        Expect.Equal("Stand, up", e.Title);
        Expect.Equal(At(2026, 11, 30, 9), e.Start);
        Expect.Equal(At(2026, 11, 30, 10), e.End);
        Expect.False(e.IsAllDay);
        Expect.True(e.Notes?.StartsWith("Line one\nJoin", StringComparison.Ordinal) == true);
        Expect.Equal("teams.microsoft.com", e.MeetingUrl?.Host);
    }

    [Test]
    public static void ReadsIanaUtcFloatingAndPathZones()
    {
        var feed = Feed(
            Event("UID:g", "DTSTART;TZID=Europe/London:20261130T090000", "SUMMARY:London"),
            Event("UID:z", "DTSTART:20261130T090000Z", "SUMMARY:UTC"),
            Event("UID:f", "DTSTART:20261130T090000", "SUMMARY:Floating"),
            Event("UID:m", "DTSTART;TZID=/mozilla.org/20050126_1/Europe/Istanbul:20261130T080000", "SUMMARY:Path"));
        var events = Between(feed, At(2026, 11, 30), At(2026, 12, 1)).ToDictionary(e => e.Title, e => e.Start);
        Expect.Equal(At(2026, 11, 30, 12), events["London"]);
        Expect.Equal(At(2026, 11, 30, 12), events["UTC"]);
        Expect.Equal(At(2026, 11, 30, 9), events["Floating"]);
        Expect.Equal(At(2026, 11, 30, 8), events["Path"]);
    }

    [Test]
    public static void FloatingTimesFollowTheCalendarsOwnZone()
    {
        var feed = string.Join("\r\n", "BEGIN:VCALENDAR", "X-WR-TIMEZONE:Europe/London",
            Event("UID:f", "DTSTART:20261130T090000", "SUMMARY:Floating"), "END:VCALENDAR");
        Expect.Equal(At(2026, 11, 30, 12), Between(feed, At(2026, 11, 30), At(2026, 12, 1))[0].Start);
    }

    [Test]
    public static void AnUnknownZoneFallsBackToItsVTimezoneOffset()
    {
        var feed = Feed(
            "BEGIN:VTIMEZONE", "TZID:Customized Time Zone", "BEGIN:STANDARD", "DTSTART:16010101T000000",
            "TZOFFSETFROM:+0500", "TZOFFSETTO:+0500", "END:STANDARD", "END:VTIMEZONE",
            Event("UID:c", "DTSTART;TZID=Customized Time Zone:20261130T090000", "SUMMARY:Custom"));
        Expect.Equal(new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero), Between(feed, At(2026, 11, 30), At(2026, 12, 1))[0].Start);
    }

    [Test]
    public static void AllDayEventsCoverTheirDays()
    {
        var feed = Feed(Event("UID:d", "DTSTART;VALUE=DATE:20261130", "DTEND;VALUE=DATE:20261202", "SUMMARY:Trip"));
        var events = Between(feed, At(2026, 12, 1), At(2026, 12, 2));
        Expect.Equal(1, events.Count);
        Expect.True(events[0].IsAllDay);
        Expect.Equal(At(2026, 11, 30), events[0].Start);
        Expect.Equal(At(2026, 12, 2), events[0].End);
        Expect.Equal(0, Between(feed, At(2026, 12, 2), At(2026, 12, 3)).Count);
    }

    [Test]
    public static void ReadsDurations()
    {
        Expect.Equal<TimeSpan?>(TimeSpan.FromMinutes(90), IcsTime.ParseDuration("PT1H30M"));
        Expect.Equal<TimeSpan?>(TimeSpan.FromDays(1), IcsTime.ParseDuration("P1D"));
        Expect.Equal<TimeSpan?>(TimeSpan.FromMinutes(-15), IcsTime.ParseDuration("-PT15M"));
        Expect.Equal<TimeSpan?>(TimeSpan.FromDays(14), IcsTime.ParseDuration("P2W"));
        Expect.Equal<TimeSpan?>(null, IcsTime.ParseDuration("PT"));
        Expect.Equal<TimeSpan?>(null, IcsTime.ParseDuration("P1H"));
        Expect.Equal<TimeSpan?>(null, IcsTime.ParseDuration("P99999999D"));
        var feed = Feed(Event("UID:u", "DTSTART:20261130T120000Z", "DURATION:PT1H30M", "SUMMARY:Long"));
        var e = Between(feed, At(2026, 11, 30), At(2026, 12, 1))[0];
        Expect.Equal(TimeSpan.FromMinutes(90), e.End - e.Start);
    }

    [Test]
    public static void WeeklyByDayWithCount()
    {
        var feed = Feed(Event("UID:w", "DTSTART;TZID=Europe/Istanbul:20261102T100000", "DTEND;TZID=Europe/Istanbul:20261102T110000",
            "RRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=5", "SUMMARY:Gym"));
        var events = Between(feed, At(2026, 11, 1), At(2026, 12, 1));
        Expect.SequenceEqual([new DateOnly(2026, 11, 2), new(2026, 11, 4), new(2026, 11, 9), new(2026, 11, 11), new(2026, 11, 16)], Days(events));
        Expect.Equal(At(2026, 11, 11, 10), Between(feed, At(2026, 11, 10), At(2026, 11, 12)).Single().Start);
    }

    [Test]
    public static void MonthlyNthWeekdayAndSetPosition()
    {
        DateOnly[] secondMondays = [new(2026, 11, 9), new(2026, 12, 14), new(2027, 1, 11), new(2027, 2, 8), new(2027, 3, 8)];
        var google = Feed(Event("UID:n", "DTSTART;TZID=Turkey Standard Time:20261109T140000", "RRULE:FREQ=MONTHLY;BYDAY=2MO", "SUMMARY:Review"));
        Expect.SequenceEqual(secondMondays, Days(Between(google, At(2026, 11, 1), At(2027, 4, 1))));
        var outlook = Feed(Event("UID:o", "DTSTART;TZID=Turkey Standard Time:20261109T140000", "RRULE:FREQ=MONTHLY;INTERVAL=1;BYDAY=MO;BYSETPOS=2", "SUMMARY:Review"));
        Expect.SequenceEqual(secondMondays, Days(Between(outlook, At(2026, 11, 1), At(2027, 4, 1))));
        var lastFriday = Feed(Event("UID:l", "DTSTART:20261127T090000Z", "RRULE:FREQ=MONTHLY;BYDAY=-1FR;COUNT=3", "SUMMARY:Demo"));
        Expect.SequenceEqual([new DateOnly(2026, 11, 27), new(2026, 12, 25), new(2027, 1, 29)], Days(Between(lastFriday, At(2026, 11, 1), At(2027, 6, 1))));
    }

    [Test]
    public static void MonthlyByMonthDaySkipsShortMonths()
    {
        var feed = Feed(Event("UID:e", "DTSTART;VALUE=DATE:20261031", "RRULE:FREQ=MONTHLY;BYMONTHDAY=31;COUNT=3", "SUMMARY:Rent"));
        Expect.SequenceEqual([new DateOnly(2026, 10, 31), new(2026, 12, 31), new(2027, 1, 31)], Days(Between(feed, At(2026, 10, 1), At(2027, 6, 1))));
        var last = Feed(Event("UID:e", "DTSTART;VALUE=DATE:20261031", "RRULE:FREQ=MONTHLY;BYMONTHDAY=-1;COUNT=3", "SUMMARY:Close"));
        Expect.SequenceEqual([new DateOnly(2026, 10, 31), new(2026, 11, 30), new(2026, 12, 31)], Days(Between(last, At(2026, 10, 1), At(2027, 6, 1))));
    }

    [Test]
    public static void YearlyOnLeapDayAndByMonthWeekday()
    {
        var leap = Feed(Event("UID:y", "DTSTART;VALUE=DATE:20200229", "RRULE:FREQ=YEARLY", "SUMMARY:Leap"));
        Expect.SequenceEqual([new DateOnly(2028, 2, 29)], Days(Between(leap, At(2026, 1, 1), At(2030, 1, 1))));
        var thanksgiving = Feed(Event("UID:t", "DTSTART;VALUE=DATE:20241128", "RRULE:FREQ=YEARLY;BYMONTH=11;BYDAY=4TH", "SUMMARY:Thanksgiving"));
        Expect.SequenceEqual([new DateOnly(2026, 11, 26)], Days(Between(thanksgiving, At(2026, 1, 1), At(2027, 1, 1))));
    }

    [Test]
    public static void UntilIsInclusive()
    {
        var feed = Feed(Event("UID:u", "DTSTART:20261128T080000Z", "RRULE:FREQ=DAILY;UNTIL=20261130T080000Z", "SUMMARY:Daily"));
        Expect.SequenceEqual([new DateOnly(2026, 11, 28), new(2026, 11, 29), new(2026, 11, 30)], Days(Between(feed, At(2026, 11, 27), At(2026, 12, 5))));
        var dated = Feed(Event("UID:v", "DTSTART;VALUE=DATE:20261128", "RRULE:FREQ=DAILY;UNTIL=20261129", "SUMMARY:Daily"));
        Expect.Equal(2, Between(dated, At(2026, 11, 27), At(2026, 12, 5)).Count);
    }

    [Test]
    public static void ExDatesAreLeftOutButStillCount()
    {
        var feed = Feed(Event("UID:x", "DTSTART;TZID=Europe/Istanbul:20261128T080000", "RRULE:FREQ=DAILY;COUNT=4",
            "EXDATE;TZID=Europe/Istanbul:20261129T080000", "SUMMARY:Walk"));
        Expect.SequenceEqual([new DateOnly(2026, 11, 28), new(2026, 11, 30), new(2026, 12, 1)], Days(Between(feed, At(2026, 11, 27), At(2026, 12, 10))));
    }

    [Test]
    public static void ChangedAndCancelledInstancesReplaceTheirOriginals()
    {
        var feed = Feed(
            Event("UID:r", "DTSTART;TZID=Europe/Istanbul:20261130T090000", "DTEND;TZID=Europe/Istanbul:20261130T100000",
                "RRULE:FREQ=WEEKLY;COUNT=3", "SUMMARY:Weekly"),
            Event("UID:r", "RECURRENCE-ID;TZID=Europe/Istanbul:20261207T090000", "DTSTART;TZID=Europe/Istanbul:20261208T150000",
                "DTEND;TZID=Europe/Istanbul:20261208T160000", "SUMMARY:Moved"),
            Event("UID:r", "RECURRENCE-ID:20261214T060000Z", "DTSTART;TZID=Europe/Istanbul:20261214T090000", "STATUS:CANCELLED", "SUMMARY:Weekly"),
            Event("UID:gone", "DTSTART:20261201T090000Z", "STATUS:CANCELLED", "SUMMARY:Gone"));
        var events = Between(feed, At(2026, 11, 29), At(2026, 12, 20));
        Expect.SequenceEqual(["Weekly", "Moved"], events.Select(e => e.Title));
        Expect.Equal(At(2026, 12, 8, 15), events[1].Start);
    }

    [Test]
    public static void RepeatsKeepTheirWallClockAcrossDaylightSaving()
    {
        var feed = Feed(Event("UID:ny", "DTSTART;TZID=America/New_York:20261026T090000", "RRULE:FREQ=WEEKLY;COUNT=3", "SUMMARY:Standup"));
        var events = Between(feed, At(2026, 10, 25), At(2026, 11, 20));
        Expect.Equal(new DateTimeOffset(2026, 10, 26, 13, 0, 0, TimeSpan.Zero), events[0].Start);
        Expect.Equal(new DateTimeOffset(2026, 11, 2, 14, 0, 0, TimeSpan.Zero), events[1].Start);
    }

    [Test]
    public static void OldDailySeriesJumpToTheWindow()
    {
        var feed = Feed(Event("UID:o", "DTSTART;TZID=Europe/Istanbul:20000101T070000", "RRULE:FREQ=DAILY", "SUMMARY:Pills"));
        var events = Between(feed, At(2026, 11, 30), At(2026, 12, 1));
        Expect.Equal(1, events.Count);
        Expect.Equal(At(2026, 11, 30, 7), events[0].Start);
    }

    [Test]
    public static void RDatesAddStarts()
    {
        var feed = Feed(Event("UID:rd", "DTSTART:20261130T090000Z", "RDATE:20261202T090000Z,20261203T090000Z", "SUMMARY:Extra"));
        Expect.Equal(3, Between(feed, At(2026, 11, 29), At(2026, 12, 5)).Count);
    }

    [Test]
    public static void UnsupportedRulesKeepOnlyTheFirstOccurrence()
    {
        var feed = Feed(Event("UID:h", "DTSTART:20261130T090000Z", "RRULE:FREQ=HOURLY;COUNT=5", "SUMMARY:Hourly"));
        Expect.Equal(1, Between(feed, At(2026, 11, 29), At(2026, 12, 5)).Count);
    }

    [Test]
    public static void OldSingleEventsAreLeftOutWhenReading()
    {
        var feed = Feed(
            Event("UID:old", "DTSTART:20200101T090000Z", "SUMMARY:Old"),
            Event("UID:new", "DTSTART:20261201T090000Z", "SUMMARY:New"),
            Event("UID:rep", "DTSTART:20200101T090000Z", "RRULE:FREQ=YEARLY", "SUMMARY:Birthday"));
        Expect.Equal(2, IcsCalendar.Parse(feed, At(2025, 1, 1), Local).EventCount);
    }

    [Test]
    public static void UpcomingDropsWhatEndedAndNextChangeFindsJoin()
    {
        var feed = Feed(
            Event("UID:1", "DTSTART;TZID=Europe/Istanbul:20261130T080000", "DTEND;TZID=Europe/Istanbul:20261130T090000", "SUMMARY:Done"),
            Event("UID:2", "DTSTART;TZID=Europe/Istanbul:20261130T110000", "DTEND;TZID=Europe/Istanbul:20261130T120000",
                "LOCATION:https://meet.google.com/abc-defg-hij", "SUMMARY:Call"),
            Event("UID:3", "DTSTART;VALUE=DATE:20261201", "SUMMARY:Holiday"));
        var calendar = IcsCalendar.Parse(feed, local: Local);
        var now = At(2026, 11, 30, 10);
        var upcoming = CalendarDays.Upcoming(calendar, now, Local);
        Expect.SequenceEqual(["Call", "Holiday"], upcoming.Select(e => e.Title));
        Expect.Equal(At(2026, 11, 30, 10, 45), CalendarDays.NextChange(upcoming, now, Local));
        Expect.Equal("Call", CalendarDays.NextReminder(upcoming, now)?.Title);
        Expect.True(MeetingLink.CanJoin(upcoming[0].Start, upcoming[0].End, At(2026, 11, 30, 10, 50)));
        Expect.False(MeetingLink.CanJoin(upcoming[0].Start, upcoming[0].End, At(2026, 11, 30, 10, 40)));
    }

    [Test]
    public static void MonthCellsStartOnTheUsersFirstDay()
    {
        // 1 November 2026 is a Sunday.
        var monday = CalendarDays.MonthCells(2026, 11, DayOfWeek.Monday);
        Expect.Equal(36, monday.Count);
        Expect.Equal<DateOnly?>(null, monday[5]);
        Expect.Equal<DateOnly?>(new DateOnly(2026, 11, 1), monday[6]);
        Expect.Equal<DateOnly?>(new DateOnly(2026, 11, 1), CalendarDays.MonthCells(2026, 11, DayOfWeek.Sunday)[0]);
    }

    [Test]
    public static void FindsKnownMeetingServicesOnly()
    {
        Expect.Equal("us02web.zoom.us", MeetingLink.Find(["https://us02web.zoom.us/j/123?pwd=x"], [])?.Host);
        Expect.Equal("meet.google.com", MeetingLink.Find([null], [null, "Room 4", "Join: https://meet.google.com/abc-defg-hij thanks."])?.Host);
        Expect.Equal<Uri?>(null, MeetingLink.Find([], ["See https://example.com/zoom.us"]));
        Expect.Equal<Uri?>(null, MeetingLink.Find(["http://zoom.us/j/1"], []));
        Expect.Equal<Uri?>(null, MeetingLink.Find([], ["https://evilzoom.us/j/1"]));
    }

    [Test]
    public static void AcceptsOnlySecureCalendarAddresses()
    {
        Expect.Equal("https://outlook.live.com/owa/calendar/a/b/calendar.ics",
            IcsAddress.Normalize(" webcal://outlook.live.com/owa/calendar/a/b/calendar.ics ")?.AbsoluteUri);
        Expect.Equal("calendar.google.com",
            IcsAddress.Normalize("https://calendar.google.com/calendar/ical/abc%40group.calendar.google.com/private-123/basic.ics")?.Host);
        Expect.Equal<Uri?>(null, IcsAddress.Normalize("http://example.com/a.ics"));
        Expect.Equal<Uri?>(null, IcsAddress.Normalize("https://user:pw@example.com/a.ics"));
        Expect.Equal<Uri?>(null, IcsAddress.Normalize("not an address"));
        Expect.Equal<Uri?>(null, IcsAddress.Normalize(""));
        Expect.True(IcsAddress.LooksLikeCalendar("﻿\r\nBEGIN:VCALENDAR\r\nEND:VCALENDAR"));
        Expect.False(IcsAddress.LooksLikeCalendar("<html><body>Sign in</body></html>"));
    }

    [Test]
    public static void HostileFeedsStayBounded()
    {
        var nested = string.Concat(Enumerable.Repeat("BEGIN:X\r\n", 50_000));
        Expect.Equal(1, IcsReader.Read(nested).Count);
        var longTitle = Feed(Event("UID:l", "DTSTART:20261130T090000Z", "SUMMARY:" + new string('a', 5000) + "\u0007"));
        var title = Between(longTitle, At(2026, 11, 30), At(2026, 12, 1))[0].Title;
        Expect.Equal(200, title.Length);
        Expect.True(title.EndsWith('…'));
    }
}
