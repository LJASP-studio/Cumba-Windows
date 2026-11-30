using Cumba.Core.Ics;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// The calendar behind the Calendar widget, on the UI thread: a published calendar's secret
/// ICS address (Outlook.com or Google, no account), read at most every 15 minutes while the
/// widget is on screen, and once at start when it's in a tab. The last good copy stays in
/// memory, so other days and the meeting reminder need no request. Nothing goes out while
/// the widget isn't in a tab. --fake-calendar uses a built-in sample instead.
/// </summary>
internal sealed class CalendarFeed
{
    public const string Kind = "calendar";
    /// <summary>Only whether an address is saved; the address itself is in the Credential Locker.</summary>
    public const string AddressSetKey = "calendar.icsAddressSet";
    public const string ReminderKey = "calendar.reminderMinutes";

    private const int MaxBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);

    private readonly AppModel model;
    private readonly CalendarReminder reminder;
    private readonly HashSet<object> viewers = [];
    private readonly bool fake = LaunchOptions.Current.FakeCalendar;
    private DateTimeOffset? fetchedAt;
    private DateTimeOffset? failedAt;
    private DateOnly upcomingDay;
    private int generation;
    private bool fetching;
    private bool wasInTab;

    public CalendarFeed(DispatcherQueue queue, AppModel model, LiveActivities live)
    {
        this.model = model;
        reminder = new CalendarReminder(queue, live, model.Strings);
        reminder.Due += RefreshUpcoming;
        wasInTab = InTab;
        model.Changed += OnModelChanged;
        Shared = this;
    }

    /// <summary>
    /// The one feed, for the Settings section (whose context has no services); set when the
    /// app creates the feed.
    /// </summary>
    public static CalendarFeed? Shared { get; private set; }

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    public bool HasAddress => fake || model.Settings.GetFlag(AddressSetKey, false);

    /// <summary>The last calendar read well; null before the first.</summary>
    public IcsCalendar? Calendar { get; private set; }

    /// <summary>Today's and tomorrow's events from the last calendar, as of when they were worked out.</summary>
    public IReadOnlyList<CalendarOccurrence> Upcoming { get; private set; } = [];

    public bool IsLoading => fetching;

    /// <summary>The last request failed (the calendar shown, if any, is older).</summary>
    public bool Failed { get; private set; }

    /// <summary>Minutes before a meeting to count down beside the notch; 0 is off.</summary>
    public int ReminderMinutes
    {
        get
        {
            var minutes = (int)model.Settings.GetNumber(ReminderKey, 0);
            return CalendarDays.ReminderChoices.Contains(minutes) ? minutes : 0;
        }
    }

    private bool InTab => model.Layout.Tabs.Any(t => t.Widgets.Contains(Kind));

    /// <summary>Once at start: read the calendar if the widget is in a tab and an address is saved.</summary>
    public void Start()
    {
        if (InTab && HasAddress)
        {
            Fetch();
        }
    }

    public void SetOnScreen(object viewer, bool onScreen)
    {
        if (!(onScreen ? viewers.Add(viewer) : viewers.Remove(viewer)) || !onScreen || viewers.Count != 1)
        {
            return;
        }
        var now = DateTimeOffset.Now;
        if (HasAddress && !fetching && !(fetchedAt is { } at && now - at < RefreshInterval && now >= at)
            && !(failedAt is { } failed && now - failed < RetryAfterFailure && now >= failed))
        {
            Fetch();
        }
        else
        {
            RefreshUpcoming();
        }
    }

    /// <summary>Every event of one day, ended ones too, from the calendar in memory.</summary>
    public Task<IReadOnlyList<CalendarOccurrence>> DayAsync(DateOnly day)
    {
        if (Calendar is not { } calendar)
        {
            return Task.FromResult<IReadOnlyList<CalendarOccurrence>>([]);
        }
        var local = TimeZoneInfo.Local;
        return Task.Run(() =>
        {
            var (from, to) = CalendarDays.Window(day, local);
            return calendar.Occurrences(from, to, local);
        });
    }

    /// <summary>The list again if the day turned since it was worked out (the widget asks at its timer).</summary>
    public void Touch()
    {
        if (Calendar is not null && upcomingDay != DateOnly.FromDateTime(DateTime.Now))
        {
            RefreshUpcoming();
        }
    }

    /// <summary>From Settings: checks and keeps a new address, then reads it. False when it isn't an https or webcal address.</summary>
    public async Task<bool> SaveAddressAsync(string text)
    {
        if (IcsAddress.Normalize(text) is not { } address)
        {
            return false;
        }
        await CalendarSecret.SaveAsync(address);
        Forget();
        model.Update(s => s.WithValue(AddressSetKey, true), ModelChange.Widgets);
        Log.Write($"calendar address saved");
        Fetch();
        return true;
    }

    public async Task RemoveAddressAsync()
    {
        await CalendarSecret.RemoveAsync();
        Forget();
        model.Update(s => s.WithValue(AddressSetKey, false), ModelChange.Widgets);
        Log.Write($"calendar address removed");
        Changed?.Invoke();
    }

    /// <summary>Drops the calendar in memory and anything on its way in.</summary>
    private void Forget()
    {
        generation++;
        fetching = false;
        Calendar = null;
        Upcoming = [];
        fetchedAt = null;
        failedAt = null;
        Failed = false;
        reminder.Update(null, 0);
    }

    private void OnModelChanged(ModelChange what)
    {
        if ((what & ModelChange.Tabs) != 0)
        {
            var inTab = InTab;
            if (inTab && !wasInTab && HasAddress)
            {
                // Added to a tab: read once, as at start.
                Fetch();
            }
            else if (!inTab && wasInTab)
            {
                // Removed from the panel: nothing kept, nothing scheduled, nothing goes out.
                Forget();
                Changed?.Invoke();
            }
            wasInTab = inTab;
        }
        if ((what & ModelChange.Widgets) != 0)
        {
            reminder.Update(Calendar is null ? null : Upcoming, ReminderMinutes);
        }
    }

    private async void Fetch()
    {
        if (fetching || !InTab)
        {
            return;
        }
        fetching = true;
        var run = ++generation;
        Changed?.Invoke();
        try
        {
            var now = DateTimeOffset.Now;
            var local = TimeZoneInfo.Local;
            var address = fake ? null : await CalendarSecret.ReadAsync();
            if (!fake && address is null)
            {
                throw new InvalidOperationException("No saved address.");
            }
            var (calendar, upcoming) = await Task.Run(async () =>
            {
                var text = fake ? CalendarSample.Feed(now, local) : await FeedHttp.GetStringAsync(address!, MaxBytes);
                if (!IcsAddress.LooksLikeCalendar(text))
                {
                    throw new InvalidDataException("Not a calendar.");
                }
                // A year back is enough for any day the widget can show.
                var read = IcsCalendar.Parse(text, now.AddYears(-1), local);
                return (read, CalendarDays.Upcoming(read, now, local));
            });
            if (run != generation)
            {
                return;
            }
            Calendar = calendar;
            Upcoming = upcoming;
            upcomingDay = DateOnly.FromDateTime(now.LocalDateTime);
            fetchedAt = now;
            failedAt = null;
            Failed = false;
            Log.Write($"calendar read: {calendar.EventCount} events");
        }
        catch (Exception e)
        {
            if (run != generation)
            {
                return;
            }
            Failed = true;
            failedAt = DateTimeOffset.Now;
            Log.Write($"calendar request failed: {FeedHttp.Describe(e)}");
        }
        fetching = false;
        reminder.Update(Calendar is null ? null : Upcoming, ReminderMinutes);
        Changed?.Invoke();
    }

    /// <summary>Works out today's and tomorrow's events again from the calendar in memory.</summary>
    private async void RefreshUpcoming()
    {
        if (Calendar is not { } calendar)
        {
            return;
        }
        var run = generation;
        var now = DateTimeOffset.Now;
        var local = TimeZoneInfo.Local;
        try
        {
            var upcoming = await Task.Run(() => CalendarDays.Upcoming(calendar, now, local));
            if (run != generation || Calendar != calendar)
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
