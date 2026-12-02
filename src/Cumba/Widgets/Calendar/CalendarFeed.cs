using Cumba.Account;
using Cumba.Core.Ics;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// The calendars behind the Calendar widget, on the UI thread, shown together as the Mac
/// shows all of its calendars: the connected Microsoft account's Outlook calendars, and any
/// published calendars' secret ICS addresses (Google, iCloud, Outlook.com), each in its own
/// color. They're read at most every 15 minutes while the widget is on screen, and once at
/// start when it's in a tab; the last good copies stay in memory, so other days and the
/// meeting reminder need no request. Nothing goes out while the widget isn't in a tab.
/// --fake-calendar uses a built-in sample instead.
/// </summary>
internal sealed partial class CalendarFeed
{
    public const string Kind = "calendar";
    public const string ReminderKey = "calendar.reminderMinutes";
    /// <summary>The Outlook calendars are shown (set when the account is connected from the calendar's settings).</summary>
    public const string OutlookKey = "calendar.outlook";

    private const int MaxBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);

    private readonly AppModel model;
    private readonly CalendarReminder reminder;
    private readonly HashSet<object> viewers = [];
    private readonly bool fake = LaunchOptions.Current.FakeCalendar;
    private readonly Dictionary<string, IcsCalendar> ics = [];
    private readonly HashSet<string> failedSources = [];
    private readonly OutlookCalendar outlook = new();
    private bool outlookLoaded;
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

    /// <summary>The saved ICS addresses (ids and colors; the addresses are in the Credential Locker).</summary>
    public IReadOnlyList<IcsSource> Sources =>
        IcsSources.Read(model.Settings.GetNode(IcsSources.Key), model.Settings.GetFlag(IcsSources.OldFlagKey, false));

    /// <summary>What's read: the saved addresses, or the sample with --fake-calendar.</summary>
    private IReadOnlyList<IcsSource> ReadSources => fake ? [new IcsSource(SampleId, null)] : Sources;

    private const string SampleId = "ics";

    /// <summary>The Outlook calendars are on and the account allows reading them.</summary>
    public bool UsesOutlook =>
        model.Settings.GetFlag(OutlookKey, false) && MicrosoftAccount.Shared is { State: AccountState.SignedIn } account
        && account.Has(GraphApp.Scopes.Calendar);

    /// <summary>A calendar to read: the account's, an address, or the sample.</summary>
    public bool HasSource => fake || UsesOutlook || Sources.Count > 0;

    /// <summary>At least one calendar was read well.</summary>
    public bool HasData => ics.Count > 0 || outlookLoaded;

    /// <summary>Today's and tomorrow's events from every calendar, as of when they were worked out.</summary>
    public IReadOnlyList<CalendarOccurrence> Upcoming { get; private set; } = [];

    public bool IsLoading => fetching;

    /// <summary>The last read of some calendar failed (what's shown of it, if anything, is older).</summary>
    public bool Failed => failedSources.Count > 0;

    /// <summary>The name an ICS feed gives itself, once read.</summary>
    public string? NameOf(string sourceId) => ics.GetValueOrDefault(sourceId)?.Name;

    public bool FailedToRead(string sourceId) => failedSources.Contains(sourceId);

    /// <summary>The Outlook calendars' last read failed.</summary>
    public bool OutlookFailed => failedSources.Contains(OutlookId);

    /// <summary>Minutes before a meeting to count down beside the notch; 0 is off.</summary>
    public int ReminderMinutes
    {
        get
        {
            var minutes = (int)model.Settings.GetNumber(ReminderKey, 0);
            return CalendarDays.ReminderChoices.Contains(minutes) ? minutes : 0;
        }
    }

    private const string OutlookId = "outlook";

    private bool InTab => model.Layout.Tabs.Any(t => t.Widgets.Contains(Kind));

    /// <summary>Once at start: read the calendars if the widget is in a tab and has some.</summary>
    public void Start()
    {
        if (MicrosoftAccount.Shared is { } account)
        {
            account.Changed += OnAccountChanged;
        }
        if (InTab && HasSource)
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
        if (HasSource && !fetching && !(fetchedAt is { } at && now - at < RefreshInterval && now >= at)
            && !(failedAt is { } failed && now - failed < RetryAfterFailure && now >= failed))
        {
            Fetch();
        }
        else
        {
            RefreshUpcoming();
        }
    }

    /// <summary>Every event of one day, ended ones too: from memory, or for Outlook read now if that day isn't loaded.</summary>
    public async Task<IReadOnlyList<CalendarOccurrence>> DayAsync(DateOnly day)
    {
        var local = TimeZoneInfo.Local;
        var (from, to) = CalendarDays.Window(day, local);
        if (UsesOutlook && outlookLoaded && !outlook.Covers(from, to))
        {
            // The whole month around it, so the next days the strip shows are there too.
            var month = new DateOnly(day.Year, day.Month, 1);
            var (monthFrom, _) = CalendarDays.Window(month, local);
            var (_, monthTo) = CalendarDays.Window(month.AddMonths(1).AddDays(-1), local);
            try
            {
                await outlook.LoadAsync(monthFrom, monthTo, local);
            }
            catch (Exception e)
            {
                Log.Write($"outlook day failed: {e.GetType().Name}");
            }
        }
        var calendars = ics.ToList();
        var sources = ReadSources;
        var outlookEvents = UsesOutlook && outlook.Covers(from, to) ? outlook.Events(from, to).ToList() : [];
        return await Task.Run(() => CalendarDays.Merge(
            calendars.Select(c => Colored(c.Value.Occurrences(from, to, local), sources, c.Key)).Append(outlookEvents)));
    }

    /// <summary>The list again if the day turned since it was worked out (the widget asks at its timer).</summary>
    public void Touch()
    {
        if (HasData && upcomingDay != DateOnly.FromDateTime(DateTime.Now))
        {
            RefreshUpcoming();
        }
    }

    /// <summary>Drops every calendar in memory and anything on its way in.</summary>
    private void Forget()
    {
        generation++;
        fetching = false;
        ics.Clear();
        outlook.Clear();
        outlookLoaded = false;
        failedSources.Clear();
        Upcoming = [];
        fetchedAt = null;
        failedAt = null;
        reminder.Update(null, 0);
    }

    private void OnAccountChanged()
    {
        if (!UsesOutlook && outlookLoaded)
        {
            // Disconnected: the account's events go with it.
            outlook.Clear();
            outlookLoaded = false;
            failedSources.Remove(OutlookId);
            RefreshUpcoming();
            Changed?.Invoke();
        }
        else if (UsesOutlook && !outlookLoaded && InTab)
        {
            Fetch();
        }
    }

    private void OnModelChanged(ModelChange what)
    {
        if ((what & ModelChange.Tabs) != 0)
        {
            var inTab = InTab;
            if (inTab && !wasInTab && HasSource)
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
            reminder.Update(HasData ? Upcoming : null, ReminderMinutes);
        }
    }

    private static IEnumerable<CalendarOccurrence> Colored(IEnumerable<CalendarOccurrence> events, IReadOnlyList<IcsSource> sources, string id)
    {
        var source = sources.FirstOrDefault(s => s.Id == id);
        if (source is null)
        {
            return [];
        }
        var color = IcsSources.ColorOf(sources, source);
        return events.Select(e => e with { Color = color, Id = id + "/" + e.Id });
    }
}
