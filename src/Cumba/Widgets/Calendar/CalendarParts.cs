using System.Globalization;
using Cumba.Core.Input;
using Cumba.Core.Ics;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>The calendar widget's rows and labels, in the panel's look, as of one moment.</summary>
/// <param name="color">The calendar's own color, when the feed has one; the accent otherwise.</param>
internal sealed class CalendarParts(PanelLook look, Localizer strings, DateTimeOffset now, HexColor? color = null)
{
    public PanelLook Look => look;
    public Localizer Strings => strings;
    public DateTimeOffset Now => now;
    public CultureInfo Culture => strings.Culture;
    public SolidColorBrush Accent => look.Accent;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The events, or a calm note when there are none; past the limit, "+2 more".</summary>
    public FrameworkElement EventList(IReadOnlyList<CalendarOccurrence> events, int limit, bool isToday)
    {
        if (events.Count == 0)
        {
            var empty = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            empty.Children.Add(new FontIcon
            {
                FontFamily = new FontFamily(SymbolMap.FontFamily),
                Glyph = "",
                FontSize = look.Size(PanelLook.Title3),
                Foreground = look.Secondary,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            var note = FeedWidgetParts.Note(look, strings[isToday ? "Nothing planned for today and tomorrow." : "Nothing planned for this day."], PanelLook.Callout);
            note.TextAlignment = TextAlignment.Center;
            note.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(note);
            return empty;
        }
        var list = new StackPanel { Spacing = 6 };
        foreach (var e in events.Take(limit))
        {
            list.Children.Add(EventRow(e));
        }
        if (events.Count > limit)
        {
            list.Children.Add(FeedWidgetParts.Label(look, strings.Plural("+%lld more", events.Count - limit), 9, look.Secondary, FontWeights.Normal));
        }
        return list;
    }

    /// <summary>
    /// One event: a colored bar, title and time, and Join for a call from 15 minutes before
    /// its start until its end. Resting on it shows the location and notes; ended ones are dimmed.
    /// </summary>
    public Grid EventRow(CalendarOccurrence e)
    {
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var bar = (e.Color ?? color) is { } own ? new SolidColorBrush(own.ToColor()) : Accent;
        row.Children.Add(new Border { Width = 3, Height = 26, CornerRadius = new CornerRadius(1.5), Background = bar, VerticalAlignment = VerticalAlignment.Center });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(FeedWidgetParts.Label(look, e.Title, PanelLook.Caption, look.Foreground, FontWeights.Medium));
        texts.Children.Add(FeedWidgetParts.Label(look, TimeText(e), 9, look.Secondary, FontWeights.Normal));
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        if (e.MeetingUrl is { } url && MeetingLink.CanJoin(e.Start, e.End, now))
        {
            var join = Join(url);
            Grid.SetColumn(join, 2);
            row.Children.Add(join);
        }
        row.Opacity = e.End <= now ? 0.5 : 1;
        var details = string.Join("\n\n", new[] { e.Location, e.Notes }.Where(t => !string.IsNullOrEmpty(t)));
        if (details.Length > 0)
        {
            ToolTipService.SetToolTip(row, details);
        }
        AutomationProperties.SetName(row, $"{e.Title}, {TimeText(e)}");
        return row;
    }

    /// <summary>The Mac's small prominent Join button: the accent fill with a label that stays readable on it.</summary>
    private PanelButton Join(Uri url)
    {
        var accent = look.Theme.Accent;
        var ink = accent.Contrast(HexColor.White) < 3 ? HexColor.Black : HexColor.White;
        var label = FeedWidgetParts.Label(look, strings["Join"], PanelLook.Caption, new SolidColorBrush(ink.ToColor()), FontWeights.SemiBold);
        label.Margin = new Thickness(8, 2, 8, 2);
        var fill = new Border { Background = Accent, CornerRadius = new CornerRadius(9), Child = label };
        var button = new PanelButton(fill, size: 18) { Label = strings["Join"] };
        ToolTipService.SetToolTip(button, url.Host);
        button.Click += () => FeedWidgetParts.Open(url);
        return button;
    }

    /// <summary>"Today, 14:30", "Tomorrow, all day" or "Wed 2 Dec, 09:00", as the Mac writes it.</summary>
    public string TimeText(CalendarOccurrence e)
    {
        var start = e.Start.ToLocalTime();
        var day = DateOnly.FromDateTime(start.DateTime);
        var today = Today;
        var name = day == today ? strings["Today"]
            : day == today.AddDays(1) ? strings["Tomorrow"]
            : day == today.AddDays(-1) ? strings["Yesterday"]
            : start.DateTime.ToString(RegionalFormats.DayAndMonth(Culture.DateTimeFormat, abbreviated: true), Culture);
        return e.IsAllDay
            ? strings.Format("%@, all day", name)
            : strings.Format("%@, %@", name, start.DateTime.ToString("t", Culture));
    }

    /// <summary>Above another day's events: the day and a way back to today.</summary>
    public Grid DayHeader(DateOnly day, Action today)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(FeedWidgetParts.Label(look, day.ToDateTime(TimeOnly.MinValue).ToString(RegionalFormats.DayAndMonth(Culture.DateTimeFormat, abbreviated: false), Culture), PanelLook.Caption, look.Foreground, FontWeights.SemiBold));
        var back = FeedWidgetParts.Label(look, strings["Today"], PanelLook.Caption, Accent, FontWeights.Medium);
        back.Margin = new Thickness(4, 0, 4, 0);
        var button = new PanelButton(back, size: 16) { Label = strings["Today"] };
        button.Click += today;
        Grid.SetColumn(button, 1);
        header.Children.Add(button);
        return header;
    }

    /// <summary>A day's full name for screen readers.</summary>
    public string LongDay(DateOnly day) => day.ToDateTime(TimeOnly.MinValue).ToString("D", Culture);

    /// <summary>The weekday's one letter in the app's language, as the Mac's.</summary>
    public string Letter(DayOfWeek day) => RegionalFormats.NarrowDay(strings.Language, day);
}

/// <summary>
/// Days in a row, five at a time, the shown one in the middle and the edges fading out (the
/// Mac's day strip). A click brings a day to the middle; the wheel moves a day at a time.
/// </summary>
internal sealed class CalendarDayStrip : Grid
{
    /// <summary>Kept across the strip's rebuilds, so a touchpad's small deltas add up.</summary>
    private static readonly WheelSteps Wheel = new();

    /// <summary>Days around today the strip reaches, as on the Mac.</summary>
    private const int Reach = 120;
    private static readonly double[] Fades = [1, 0.8, 0.45];

    public CalendarDayStrip(CalendarParts parts, DateOnly shown, Action<DateOnly> select)
    {
        var look = parts.Look;
        var today = CalendarParts.Today;
        for (var i = 0; i < 5; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var day = shown.AddDays(i - 2);
            var offset = day.DayNumber - today.DayNumber;
            if (Math.Abs(offset) > Reach)
            {
                continue;
            }
            var isToday = day == today;
            var isSelected = day == shown;
            var cell = new StackPanel { Spacing = 1, Padding = new Thickness(0, 2, 0, 2) };
            var letter = FeedWidgetParts.Label(look, parts.Letter(day.DayOfWeek), 9, isToday ? parts.Accent : look.Secondary, FontWeights.SemiBold);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(letter);
            var number = FeedWidgetParts.Label(look, day.Day.ToString(parts.Culture), PanelLook.Callout, isToday ? parts.Accent : look.Foreground,
                isToday || isSelected ? FontWeights.Bold : FontWeights.Medium);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(number);
            var back = new Grid();
            back.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = isSelected && !isToday ? PanelLook.White(0.14) : PanelLook.Clear,
            });
            back.Children.Add(cell);
            var button = new PanelButton(back) { Label = parts.LongDay(day), Opacity = Fades[Math.Abs(i - 2)] };
            back.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Click += () => select(day);
            SetColumn(button, i);
            Children.Add(button);
        }
        Background = PanelLook.Clear;
        PointerWheelChanged += (_, e) =>
        {
            var point = e.GetCurrentPoint(this).Properties;
            var delta = point.MouseWheelDelta;
            e.Handled = delta != 0;
            var steps = Wheel.Add(point.IsHorizontalMouseWheel ? delta : -delta, DateTimeOffset.UtcNow);
            var next = shown.AddDays(Math.Sign(steps));
            if (steps != 0 && Math.Abs(next.DayNumber - today.DayNumber) <= Reach)
            {
                select(next);
            }
        };
    }
}

/// <summary>
/// The month below its title and weekday letters (the Mac's month view, alone in its tab):
/// today filled in, the picked day ringed. The wheel pages through months; a click shows a day.
/// </summary>
internal sealed class CalendarMonthGrid : StackPanel
{
    private static readonly WheelSteps Wheel = new();

    private const int Reach = 24;
    private const double RowHeight = 14;

    private readonly CalendarParts parts;
    private readonly DateOnly selected;
    private readonly Action<DateOnly> select;
    private int monthOffset;

    public CalendarMonthGrid(CalendarParts parts, DateOnly selected, Action<DateOnly> select)
    {
        this.parts = parts;
        this.selected = selected;
        this.select = select;
        var today = CalendarParts.Today;
        monthOffset = (selected.Year - today.Year) * 12 + selected.Month - today.Month;
        Spacing = 2;
        Background = PanelLook.Clear;
        PointerWheelChanged += (_, e) =>
        {
            var delta = e.GetCurrentPoint(this).Properties.MouseWheelDelta;
            e.Handled = delta != 0;
            var steps = Wheel.Add(-delta, DateTimeOffset.UtcNow);
            var next = Math.Clamp(monthOffset + Math.Sign(steps), -Reach, Reach);
            if (steps != 0 && next != monthOffset)
            {
                monthOffset = next;
                Build();
            }
        };
        Build();
    }

    private void Build()
    {
        Children.Clear();
        var look = parts.Look;
        var today = CalendarParts.Today;
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(monthOffset);
        var title = first.Year == today.Year
            ? parts.Culture.DateTimeFormat.GetMonthName(first.Month)
            : first.ToDateTime(TimeOnly.MinValue).ToString("Y", parts.Culture);
        Children.Add(FeedWidgetParts.Label(look, parts.Culture.TextInfo.ToUpper(title), PanelLook.Caption, parts.Accent, FontWeights.Bold));
        AutomationProperties.SetName(this, first.ToDateTime(TimeOnly.MinValue).ToString("Y", parts.Culture));

        var firstDay = parts.Culture.DateTimeFormat.FirstDayOfWeek;
        var grid = new Grid();
        for (var c = 0; c < 7; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var letter = FeedWidgetParts.Label(look, parts.Letter((DayOfWeek)(((int)firstDay + c) % 7)), 9, look.Secondary, FontWeights.SemiBold);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.Height = RowHeight;
            Grid.SetColumn(letter, c);
            grid.Children.Add(letter);
        }
        var cells = CalendarDays.MonthCells(first.Year, first.Month, firstDay);
        var rows = (cells.Count + 6) / 7;
        for (var r = 0; r <= rows; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
        }
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i] is not { } day)
            {
                continue;
            }
            var cell = Cell(day, day == today, day == selected);
            Grid.SetRow(cell, i / 7 + 1);
            Grid.SetColumn(cell, i % 7);
            grid.Children.Add(cell);
        }
        Children.Add(grid);
    }

    private PanelButton Cell(DateOnly day, bool isToday, bool isSelected)
    {
        var look = parts.Look;
        var number = FeedWidgetParts.Label(look, day.Day.ToString(parts.Culture), 9, look.Foreground,
            isToday || isSelected ? FontWeights.Bold : FontWeights.Normal);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        var capsule = new Border
        {
            Width = 18,
            Height = RowHeight,
            CornerRadius = new CornerRadius(RowHeight / 2),
            Background = isToday ? parts.Accent : PanelLook.Clear,
            BorderBrush = isSelected && !isToday ? PanelLook.White(0.6) : null,
            BorderThickness = new Thickness(isSelected && !isToday ? 1 : 0),
            Child = number,
        };
        var button = new PanelButton(capsule, size: RowHeight) { Label = parts.LongDay(day) };
        button.Click += () => select(day);
        return button;
    }
}
