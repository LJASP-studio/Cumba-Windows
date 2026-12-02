using Cumba.Core.Ics;
using Cumba.Core.Live;
using Cumba.Core.Localization;
using Cumba.Core.Media;
using Cumba.Live;
using Cumba.Notch;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's meeting reminder: with a lead time set, one timer sleeps until the next timed
/// event's reminder is due, then a countdown beside the notch runs until it starts. Works
/// from the calendar in memory, so it needs no request while the panel is shut.
/// </summary>
internal sealed class CalendarReminder(DispatcherQueue queue, LiveActivities live, Localizer strings)
{
    private const string Id = "calendar.reminder";

    private readonly UiTimer timer = new(queue);
    private readonly CalendarReminderPeek peek = new(queue, strings);

    /// <summary>An event started or the day turned: the events should be worked out again.</summary>
    public event Action? Due;

    /// <summary>Shows, schedules or stops the reminder for these events; null or 0 minutes stops it.</summary>
    public void Update(IReadOnlyList<CalendarOccurrence>? events, int minutes)
    {
        timer.Cancel();
        if (events is null || minutes <= 0)
        {
            live.Dismiss(Id);
            return;
        }
        var now = DateTimeOffset.Now;
        var local = TimeZoneInfo.Local;
        var midnight = CalendarDays.Window(CalendarDays.Today(now, local), local).To;
        if (CalendarDays.NextReminder(events, now) is not { } next)
        {
            live.Dismiss(Id);
            timer.Start(midnight - now, () => Due?.Invoke());
            return;
        }
        var due = next.Start - TimeSpan.FromMinutes(minutes);
        if (due <= now)
        {
            peek.Set(next);
            live.Show(Id, LivePriority.Calendar, peek, next.Start - now);
            // Just after it starts, the next one.
            timer.Start(next.Start - now + TimeSpan.FromSeconds(1), () => Due?.Invoke());
            return;
        }
        live.Dismiss(Id);
        if (due <= midnight)
        {
            timer.Start(due - now, () => Update(events, minutes));
        }
        else
        {
            timer.Start(midnight - now, () => Due?.Invoke());
        }
    }
}

/// <summary>Beside the notch: a calendar (or video, for a call) symbol and the time left until the start.</summary>
internal sealed class CalendarReminderPeek : PeekContent
{
    private readonly FontIcon icon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock countdown = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        TextAlignment = TextAlignment.Right,
    };
    private readonly DispatcherQueueTimer tick;
    private readonly Localizer strings;
    private DateTimeOffset start;
    private Brush? calendarColor;
    private PeekStyle? style;

    public CalendarReminderPeek(DispatcherQueue queue, Localizer strings)
    {
        this.strings = strings;
        tick = queue.CreateTimer();
        tick.Interval = TimeSpan.FromSeconds(1);
        tick.Tick += (_, _) => ShowTime();
    }

    public override FrameworkElement Leading => icon;
    public override FrameworkElement Trailing => countdown;

    public void Set(CalendarOccurrence e)
    {
        start = e.Start;
        icon.Glyph = e.MeetingUrl is null ? "" : "";
        AutomationProperties.SetName(icon, strings["Calendar"]);
        // As the Mac: the symbol in the event's calendar color.
        calendarColor = e.Color is { } color ? new SolidColorBrush(color.ToColor()) : null;
        icon.Foreground = calendarColor ?? style?.Indicator;
        AutomationProperties.SetName(countdown, e.Title);
        ShowTime();
    }

    public override void Apply(PeekStyle style)
    {
        icon.FontSize = Math.Max(14, style.Height * 0.46);
        this.style = style;
        icon.Foreground = calendarColor ?? style.Indicator;
        // Segoe UI's figures are all one width, so the countdown doesn't jitter.
        countdown.FontSize = Math.Max(12, style.Height * 0.4);
        countdown.Foreground = style.Foreground;
    }

    /// <summary>The countdown ticks once a second only while it's beside the notch.</summary>
    public override void SetShown(bool shown)
    {
        if (shown)
        {
            ShowTime();
            tick.Start();
        }
        else
        {
            tick.Stop();
        }
    }

    private void ShowTime()
    {
        var left = Math.Ceiling(Math.Max(0, (start - DateTimeOffset.Now).TotalSeconds));
        countdown.Text = NowPlaying.FormatTime(TimeSpan.FromSeconds(left));
    }
}
