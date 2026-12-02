using System.Text.Json.Nodes;
using Cumba.Core.Ics;
using Cumba.Core.Themes;
using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>Reading the calendars, and the addresses and Outlook switch Settings changes.</summary>
internal sealed partial class CalendarFeed
{
    private bool fetchAgain;

    /// <summary>From Settings: checks and keeps a new address, then reads it. False when it isn't an https or webcal address or the list is full.</summary>
    public async Task<bool> AddAddressAsync(string text)
    {
        var sources = Sources;
        if (IcsAddress.Normalize(text) is not { } address || sources.Count >= IcsSources.Max)
        {
            return false;
        }
        var id = IcsSources.NewId();
        await CalendarSecret.SaveAsync(id, address);
        // Its own color from the start, so removing another address doesn't change it.
        var used = sources.Select(s => IcsSources.ColorOf(sources, s)).ToHashSet();
        var color = IcsSources.Palette.FirstOrDefault(c => !used.Contains(c), IcsSources.Palette[sources.Count % IcsSources.Palette.Count]);
        SaveSources([.. sources, new IcsSource(id, color)]);
        Log.Write($"calendar address added ({sources.Count + 1})");
        FetchSoon();
        return true;
    }

    public async Task RemoveAddressAsync(string id)
    {
        await CalendarSecret.RemoveAsync(id);
        SaveSources(Sources.Where(s => s.Id != id).ToList());
        ics.Remove(id);
        failedSources.Remove(id);
        Log.Write($"calendar address removed");
        RefreshUpcoming();
        Changed?.Invoke();
    }

    public void SetColor(string id, HexColor color)
    {
        SaveSources(Sources.Select(s => s.Id == id ? s with { Color = color } : s).ToList());
        RefreshUpcoming();
    }

    /// <summary>Shows the account's Outlook calendars or stops; the account itself stays connected.</summary>
    public void SetOutlook(bool on)
    {
        model.Update(s => s.WithValue(OutlookKey, on), ModelChange.Widgets);
        if (on)
        {
            FetchSoon();
        }
        else
        {
            outlook.Clear();
            outlookLoaded = false;
            failedSources.Remove(OutlookId);
            RefreshUpcoming();
            Changed?.Invoke();
        }
    }

    private void SaveSources(IReadOnlyList<IcsSource> sources) =>
        model.Update(s => s.WithValue(IcsSources.Key, IcsSources.Write(sources)).WithValue(IcsSources.OldFlagKey, (JsonNode?)null), ModelChange.Widgets);

    /// <summary>Reads again now, or right after the read that's under way.</summary>
    private void FetchSoon()
    {
        fetchedAt = null;
        if (fetching)
        {
            fetchAgain = true;
            return;
        }
        Fetch();
    }

    private async void Fetch()
    {
        if (fetching || !InTab)
        {
            return;
        }
        fetching = true;
        fetchAgain = false;
        var run = ++generation;
        Changed?.Invoke();
        var now = DateTimeOffset.Now;
        var local = TimeZoneInfo.Local;
        var sources = ReadSources;
        var reads = sources.Select(s => ReadIcsAsync(s.Id, now, local)).ToList();
        var outlookOk = (bool?)null;
        if (UsesOutlook)
        {
            // Last month to the month after next; other days are read when they're shown.
            var today = CalendarDays.Today(now, local);
            var (from, _) = CalendarDays.Window(new DateOnly(today.Year, today.Month, 1).AddMonths(-1), local);
            var (_, to) = CalendarDays.Window(new DateOnly(today.Year, today.Month, 1).AddMonths(3).AddDays(-1), local);
            try
            {
                outlook.Clear();
                await outlook.LoadAsync(from, to, local);
                outlookOk = true;
            }
            catch (Exception e)
            {
                outlookOk = false;
                Log.Write($"outlook calendar failed: {e.GetType().Name} {(e as Core.Graph.GraphException)?.Status}");
            }
        }
        var results = await Task.WhenAll(reads);
        if (run != generation)
        {
            return;
        }
        for (var i = 0; i < sources.Count; i++)
        {
            if (results[i] is { } calendar)
            {
                ics[sources[i].Id] = calendar;
                failedSources.Remove(sources[i].Id);
            }
            else
            {
                // The last good copy, if any, stays.
                failedSources.Add(sources[i].Id);
            }
        }
        foreach (var gone in ics.Keys.Where(id => sources.All(s => s.Id != id)).ToList())
        {
            ics.Remove(gone);
        }
        if (outlookOk is { } ok)
        {
            outlookLoaded = ok || outlookLoaded;
            if (ok)
            {
                failedSources.Remove(OutlookId);
            }
            else
            {
                failedSources.Add(OutlookId);
            }
        }
        fetchedAt = now;
        failedAt = Failed ? now : null;
        fetching = false;
        Upcoming = await UpcomingAsync(now, local);
        upcomingDay = DateOnly.FromDateTime(now.LocalDateTime);
        reminder.Update(HasData ? Upcoming : null, ReminderMinutes);
        Changed?.Invoke();
        if (fetchAgain)
        {
            Fetch();
        }
    }

    /// <summary>One ICS address read and parsed off the UI thread; null when it failed.</summary>
    private Task<IcsCalendar?> ReadIcsAsync(string id, DateTimeOffset now, TimeZoneInfo local) => Task.Run(async () =>
    {
        try
        {
            string text;
            if (fake)
            {
                text = CalendarSample.Feed(now, local);
            }
            else
            {
                var address = await CalendarSecret.ReadAsync(id) ?? throw new InvalidOperationException("No saved address.");
                text = await FeedHttp.GetStringAsync(address, MaxBytes);
            }
            if (!IcsAddress.LooksLikeCalendar(text))
            {
                throw new InvalidDataException("Not a calendar.");
            }
            // A year back is enough for any day the widget can show.
            var calendar = IcsCalendar.Parse(text, now.AddYears(-1), local);
            Log.Write($"calendar read: {calendar.EventCount} events");
            return calendar;
        }
        catch (Exception e)
        {
            Log.Write($"calendar request failed: {FeedHttp.Describe(e)}");
            return (IcsCalendar?)null;
        }
    });

    /// <summary>Today's and tomorrow's events of every calendar, not ended yet.</summary>
    private Task<IReadOnlyList<CalendarOccurrence>> UpcomingAsync(DateTimeOffset now, TimeZoneInfo local)
    {
        var calendars = ics.ToList();
        var sources = ReadSources;
        var (from, to) = CalendarDays.Window(CalendarDays.Today(now, local), local, days: 2);
        var outlookEvents = UsesOutlook && outlook.Covers(from, to)
            ? outlook.Events(from, to).Where(e => e.End > now || (e.End <= e.Start && e.Start >= now)).ToList()
            : [];
        return Task.Run(() => CalendarDays.Merge(
            calendars.Select(c => Colored(CalendarDays.Upcoming(c.Value, now, local), sources, c.Key)).Append(outlookEvents)));
    }

    /// <summary>Works out today's and tomorrow's events again from the calendars in memory.</summary>
    private async void RefreshUpcoming()
    {
        if (!HasData)
        {
            Upcoming = [];
            reminder.Update(null, ReminderMinutes);
            return;
        }
        var run = generation;
        var now = DateTimeOffset.Now;
        try
        {
            var upcoming = await UpcomingAsync(now, TimeZoneInfo.Local);
            if (run != generation)
            {
                return;
            }
            Upcoming = upcoming;
            upcomingDay = DateOnly.FromDateTime(now.LocalDateTime);
            reminder.Update(Upcoming, ReminderMinutes);
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Log.Write($"calendar events failed: {e.GetType().Name}");
        }
    }
}
