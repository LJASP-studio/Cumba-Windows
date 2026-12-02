using Cumba.Core.Ics;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Calendar widget, from a published calendar's secret address: the month, a strip
/// of days and the coming events of today and tomorrow, with Join for a call about to start.
/// Clicking or scrolling the days shows another day; alone in its tab it shows the whole
/// month beside the events. One timer re-draws it when Join appears, an event ends or the
/// day turns, only while it's on screen.
/// </summary>
internal sealed class CalendarWidget : PanelWidget
{
    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly CalendarFeed feed;
    private readonly UiTimer refresh;
    /// <summary>A day other than today picked in the widget; null shows today. Forgotten off screen.</summary>
    private DateOnly? pickedDay;
    private IReadOnlyList<CalendarOccurrence> pickedEvents = [];
    private int pickRun;

    /// <summary>Settings at the Calendar section: the secret address field, or Remove once one is saved.</summary>
    private const string SettingsTarget = "widget.calendar/calendar-field,calendar-remove";

    public static WidgetInfo Info { get; } = new(
        "calendar", "Calendar", "Today's and tomorrow's events", "calendar",
        WidgetRegistry.Rgb(0xFF, 0x45, 0x3A), c => new CalendarWidget(c), Preferences.CalendarSettings.Build);

    public CalendarWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        feed = context.Services.Get<CalendarFeed>();
        refresh = new UiTimer(DispatcherQueue);
        feed.Changed += OnFeedChanged;
    }

    public override void Close()
    {
        feed.Changed -= OnFeedChanged;
        feed.SetOnScreen(this, false);
        refresh.Cancel();
    }

    protected override void OnScreenChanged()
    {
        if (!IsOnScreen)
        {
            pickedDay = null;
            pickedEvents = [];
            refresh.Cancel();
        }
        feed.SetOnScreen(this, IsOnScreen);
        Render();
    }

    private void OnFeedChanged()
    {
        if (pickedDay is { } day)
        {
            Pick(day);
        }
        Render();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Shows a day's events; today shows the coming events of today and tomorrow.</summary>
    private async void Pick(DateOnly day)
    {
        var picked = day == Today ? (DateOnly?)null : day;
        var run = ++pickRun;
        if (picked != pickedDay)
        {
            pickedDay = picked;
            pickedEvents = [];
            Render();
        }
        if (picked is not { } shown)
        {
            return;
        }
        try
        {
            var events = await feed.DayAsync(shown);
            if (run == pickRun && pickedDay == shown)
            {
                pickedEvents = events;
                Render();
            }
        }
        catch (Exception e)
        {
            Log.Write($"calendar day failed: {e.GetType().Name}");
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        refresh.Cancel();
        if (!feed.HasAddress || feed.Calendar is null)
        {
            Children.Add(Setup(look));
            return;
        }
        var now = DateTimeOffset.Now;
        var events = pickedDay is null
            ? feed.Upcoming.Where(e => e.End > now || (e.End <= e.Start && e.Start >= now)).ToList()
            : pickedEvents.ToList();
        var shown = pickedDay ?? Today;
        var parts = new CalendarParts(look, strings, now, feed.Calendar.Color);
        Children.Add(IsDetailed ? Detailed(parts, shown, events) : Compact(parts, shown, events));
        if (IsOnScreen)
        {
            var next = CalendarDays.NextChange(events, now, TimeZoneInfo.Local);
            refresh.Start(next - now + TimeSpan.FromMilliseconds(200), () =>
            {
                feed.Touch();
                Render();
            });
        }
    }

    /// <summary>With other widgets: the month (a click goes back to today), the day strip and two events.</summary>
    private StackPanel Compact(CalendarParts parts, DateOnly shown, IReadOnlyList<CalendarOccurrence> events)
    {
        var look = Look!;
        var month = FeedWidgetParts.Label(look, strings.Culture.DateTimeFormat.GetAbbreviatedMonthName(shown.Month), 20, look.Foreground, FontWeights.Bold);
        month.TextTrimming = TextTrimming.None;
        var monthButton = new PanelButton(month) { Label = strings["Today"] };
        monthButton.Click += () => Pick(Today);
        var strip = new CalendarDayStrip(parts, shown, Pick);
        var top = new Grid { ColumnSpacing = 6 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.Children.Add(monthButton);
        Grid.SetColumn(strip, 1);
        top.Children.Add(strip);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(top);
        stack.Children.Add(parts.EventList(events, limit: 2, isToday: pickedDay is null));
        return stack;
    }

    /// <summary>Alone in its tab: the month on the left, the day's events on the right.</summary>
    private Grid Detailed(CalendarParts parts, DateOnly shown, IReadOnlyList<CalendarOccurrence> events)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new CalendarMonthGrid(parts, shown, Pick));
        var line = new Border { Width = 1, Background = PanelLook.White(0.12) };
        Grid.SetColumn(line, 1);
        grid.Children.Add(line);
        var right = new StackPanel { Spacing = 6 };
        if (pickedDay is { } day)
        {
            right.Children.Add(parts.DayHeader(day, () => Pick(Today)));
        }
        right.Children.Add(parts.EventList(events, limit: pickedDay is null ? 4 : 3, isToday: pickedDay is null));
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    /// <summary>Before there's a calendar: what it does and where to add one, or that it couldn't be read.</summary>
    private StackPanel Setup(PanelLook look)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(FeedWidgetParts.Header(look, SymbolMap.Glyph("calendar", filled: true), strings["Calendar"], ThemeLook.SystemRed.ToColor()));
        if (!feed.HasAddress)
        {
            stack.Children.Add(FeedWidgetParts.Note(look, strings["See today's and tomorrow's events here."]));
            stack.Children.Add(FeedWidgetParts.TextButton(look, strings["win-calendar-connect"], prominent: true, () => context.OpenSettings(SettingsTarget)));
        }
        else if (feed.Failed && !feed.IsLoading)
        {
            stack.Children.Add(FeedWidgetParts.Note(look, strings["win-calendar-unavailable"]));
            stack.Children.Add(FeedWidgetParts.TextButton(look, strings["win-settings-menu"], prominent: false, () => context.OpenSettings(SettingsTarget)));
        }
        else
        {
            stack.Children.Add(FeedWidgetParts.Spinner(look));
        }
        return stack;
    }
}
