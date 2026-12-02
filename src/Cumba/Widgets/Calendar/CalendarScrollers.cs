using Cumba.Core.Ics;
using Cumba.Live;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's day strip: days in a row that scroll sideways, five in view, 120 days either
/// side of today. Scrolling settles on a day in the middle, which is then the shown one; a
/// click scrolls a day there. The edges fade out on the compositor as the row moves. Only
/// the days near the view are built. The widget keeps the strip across its renders.
/// </summary>
internal sealed partial class CalendarDayStrip : Grid
{
    private const int Reach = 120;
    private const int Count = Reach * 2 + 1;
    /// <summary>Days built on each side of the middle one.</summary>
    private const int Around = 8;
    private readonly CalendarParts parts;
    private readonly Action<DateOnly> select;
    private readonly ScrollViewer scroller;
    private readonly Border[] slots = new Border[Count];
    private readonly PanelButton?[] cells = new PanelButton?[Count];
    private readonly CompositionPropertySet layout;
    private readonly CompositionPropertySet scroll;
    private double cellWidth;
    private int shown;
    /// <summary>Where a scroll the strip started (a click on a day) is headed.</summary>
    private int? heading;
    /// <summary>A finger, touchpad or wheel moved the row; where it settles is the new day.</summary>
    private bool dragged;

    public CalendarDayStrip(CalendarParts parts, DateOnly day, Action<DateOnly> select)
    {
        this.parts = parts;
        this.select = select;
        Today = CalendarParts.Today;
        shown = Index(day);
        var row = new StackPanel { Orientation = Orientation.Horizontal, AreScrollSnapPointsRegular = true };
        for (var i = 0; i < Count; i++)
        {
            slots[i] = new Border();
            row.Children.Add(slots[i]);
        }
        scroller = new ScrollViewer
        {
            Content = row,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ZoomMode = ZoomMode.Disabled,
            HorizontalSnapPointsType = SnapPointsType.Mandatory,
            HorizontalSnapPointsAlignment = SnapPointsAlignment.Center,
            IsTabStop = false,
        };
        Children.Add(scroller);
        Background = PanelLook.Clear;
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        layout = compositor.CreatePropertySet();
        layout.InsertScalar("Width", 1);
        layout.InsertScalar("Half", 0);
        scroll = ElementCompositionPreview.GetScrollViewerManipulationPropertySet(scroller);
        SizeChanged += (_, e) => Guard(() => Place(e.NewSize.Width));
        scroller.ViewChanged += (_, e) => Guard(() => OnViewChanged(e.IsIntermediate));
        scroller.DirectManipulationStarted += (_, _) => dragged = true;
        // Taken out of the tree and back (the panel closed, the widget drew again), a scroller
        // forgets where it was: the shown day goes back to the middle.
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(() => Guard(() => ScrollTo(shown, animate: false)));
        // The scroller moves on the wheel itself, a day a notch; that counts as the person's scroll.
        AddHandler(PointerWheelChangedEvent, new PointerEventHandler((_, _) => dragged = true), handledEventsToo: true);
    }

    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Shell.Log.Write($"day strip failed: {e}");
        }
    }

    /// <summary>The day this strip was built around; a new day needs a new strip.</summary>
    public DateOnly Today { get; }

    public PanelLook Look => parts.Look;

    /// <summary>The widget shows another day: scroll it to the middle.</summary>
    public void Show(DateOnly day)
    {
        var index = Index(day);
        if (index == shown)
        {
            return;
        }
        Mark(index);
        ScrollTo(index, animate: true);
    }

    private int Index(DateOnly day) => Math.Clamp(day.DayNumber - Today.DayNumber + Reach, 0, Count - 1);

    private DateOnly DayAt(int index) => Today.AddDays(index - Reach);

    private void Place(double width)
    {
        if (width <= 0)
        {
            return;
        }
        cellWidth = width / 5;
        foreach (var slot in slots)
        {
            slot.Width = cellWidth;
        }
        layout.InsertScalar("Width", (float)cellWidth);
        layout.InsertScalar("Half", (float)(width / 2));
        Build(shown);
        ScrollTo(shown, animate: false);
    }

    private void ScrollTo(int index, bool animate)
    {
        if (cellWidth <= 0)
        {
            return;
        }
        var offset = Math.Clamp((index - 2) * cellWidth, 0, (Count - 5) * cellWidth);
        if (Math.Abs(offset - scroller.HorizontalOffset) < 0.5)
        {
            // Already there: no view change will come to end the scroll.
            heading = null;
            return;
        }
        heading = animate ? index : null;
        scroller.ChangeView(offset, null, null, disableAnimation: !animate);
    }

    private int Middle() =>
        cellWidth <= 0 ? shown : Math.Clamp((int)Math.Round((scroller.HorizontalOffset + scroller.ViewportWidth / 2) / cellWidth - 0.5), 0, Count - 1);

    private void OnViewChanged(bool intermediate)
    {
        var middle = Middle();
        Build(middle);
        if (intermediate)
        {
            return;
        }
        var chosen = dragged || heading is not null;
        heading = null;
        dragged = false;
        if (middle == shown)
        {
            return;
        }
        if (!chosen)
        {
            // Layout moved it, not the person: put the shown day back.
            ScrollTo(shown, animate: false);
            return;
        }
        Mark(middle);
        select(DayAt(middle));
    }

    /// <summary>Builds the days near this one that aren't built yet.</summary>
    private void Build(int middle)
    {
        for (var i = Math.Max(0, middle - Around); i <= Math.Min(Count - 1, middle + Around); i++)
        {
            if (cells[i] is null)
            {
                cells[i] = Cell(i);
                slots[i].Child = cells[i];
            }
        }
    }

    /// <summary>A new shown day: its cell and the old one are drawn again.</summary>
    private void Mark(int index)
    {
        var old = shown;
        shown = index;
        foreach (var i in new[] { old, index })
        {
            cells[i] = null;
            slots[i].Child = null;
        }
        Build(index);
        Build(old);
    }

    private PanelButton Cell(int index)
    {
        var look = parts.Look;
        var day = DayAt(index);
        var isToday = index == Reach;
        var isSelected = index == shown;
        var cell = new StackPanel { Spacing = 1, Padding = new Thickness(0, 2, 0, 2) };
        var letter = FeedWidgetParts.Label(look, parts.Letter(day.DayOfWeek), 9, isToday ? parts.Accent : look.Secondary, FontWeights.SemiBold);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        cell.Children.Add(letter);
        var number = FeedWidgetParts.Label(look, day.Day.ToString(parts.Culture), PanelLook.Callout, isToday ? parts.Accent : look.Foreground,
            isToday || isSelected ? FontWeights.Bold : FontWeights.Medium);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        cell.Children.Add(number);
        var back = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        back.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = isSelected && !isToday ? PanelLook.White(0.14) : PanelLook.Clear,
        });
        back.Children.Add(cell);
        var button = new PanelButton(back)
        {
            Role = PanelRole.Choice,
            ShowsSelection = false,
            IsSelected = isSelected,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(button, parts.LongDay(day));
        button.Click += () => ScrollTo(index, animate: true);
        // The content fades, not the button: the button's own scale transition owns its visual.
        Fade(back, index);
        return button;
    }

    /// <summary>The Mac's fade by distance from the middle (1, 0.8, 0.45, then 0.3), as the row moves.</summary>
    private void Fade(UIElement element, int index)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var distance = $"(Abs(({index}.5 * L.Width) + S.Translation.X - L.Half) / L.Width)";
        var fade = visual.Compositor.CreateExpressionAnimation(
            $"{distance} < 1 ? Lerp(1, 0.8, {distance}) : ({distance} < 2 ? Lerp(0.8, 0.45, {distance} - 1) : ({distance} < 3 ? Lerp(0.45, 0.3, {distance} - 2) : 0.3))");
        fade.SetReferenceParameter("L", layout);
        fade.SetReferenceParameter("S", scroll);
        visual.StartAnimation("Opacity", fade);
    }
}

/// <summary>
/// The Mac's month view: a fixed title and weekday row, and below them months one under
/// another, 24 either side of this one, that scroll up and down a page at a time. The title
/// follows the month in view and rolls to the new one. Today is filled in, the picked day
/// ringed; a click shows a day. Only the months near the view are built.
/// </summary>
internal sealed partial class CalendarMonthPager : StackPanel
{
    private const int Reach = 24;
    private const int Count = Reach * 2 + 1;
    private const double RowHeight = 14;
    /// <summary>Six weeks fit a page.</summary>
    private const double PageHeight = RowHeight * 6;

    private readonly CalendarParts parts;
    private readonly Action<DateOnly> select;
    private readonly ScrollViewer scroller;
    private readonly Border[] pages = new Border[Count];
    private readonly bool[] built = new bool[Count];
    private readonly TextBlock title;
    private readonly bool animates;
    private DateOnly selected;
    private int month;
    private bool placed;

    /// <param name="animates">Windows' animation effects are on: the title rolls.</param>
    public CalendarMonthPager(CalendarParts parts, DateOnly day, Action<DateOnly> select, bool animates)
    {
        this.parts = parts;
        this.animates = animates;
        this.select = select;
        selected = day;
        Today = CalendarParts.Today;
        month = MonthIndex(day);
        var look = parts.Look;
        Spacing = 2;
        Background = PanelLook.Clear;
        title = FeedWidgetParts.Label(look, "", PanelLook.Caption, parts.Accent, FontWeights.Bold);
        ElementCompositionPreview.SetIsTranslationEnabled(title, true);
        Children.Add(title);
        var firstDay = parts.Culture.DateTimeFormat.FirstDayOfWeek;
        var letters = new Grid();
        for (var c = 0; c < 7; c++)
        {
            letters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var letter = FeedWidgetParts.Label(look, parts.Letter((DayOfWeek)(((int)firstDay + c) % 7)), 9, look.Secondary, FontWeights.SemiBold);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.Height = RowHeight;
            Grid.SetColumn(letter, c);
            letters.Children.Add(letter);
        }
        Children.Add(letters);
        var column = new StackPanel { AreScrollSnapPointsRegular = true };
        for (var i = 0; i < Count; i++)
        {
            pages[i] = new Border { Height = PageHeight };
            column.Children.Add(pages[i]);
        }
        scroller = new ScrollViewer
        {
            Content = column,
            Height = PageHeight,
            VerticalScrollMode = ScrollMode.Enabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ZoomMode = ZoomMode.Disabled,
            VerticalSnapPointsType = SnapPointsType.Mandatory,
            VerticalSnapPointsAlignment = SnapPointsAlignment.Near,
            IsTabStop = false,
        };
        Children.Add(scroller);
        scroller.ViewChanged += (_, _) => OnViewChanged();
        scroller.Loaded += (_, _) =>
        {
            placed = true;
            Build(month);
            scroller.ChangeView(null, month * PageHeight, null, disableAnimation: true);
        };
        ShowTitle(month, roll: false);
    }

    /// <summary>The day this pager was built around; a new day needs a new pager.</summary>
    public DateOnly Today { get; }

    public PanelLook Look => parts.Look;

    /// <summary>The widget shows another day: ring it and scroll its month into view.</summary>
    public void Show(DateOnly day)
    {
        if (day == selected)
        {
            return;
        }
        var old = MonthIndex(selected);
        selected = day;
        var target = MonthIndex(day);
        foreach (var i in new[] { old, target })
        {
            built[i] = false;
        }
        Build(target);
        Build(old);
        if (placed && target != month)
        {
            scroller.ChangeView(null, target * PageHeight, null, disableAnimation: false);
        }
    }

    private int MonthIndex(DateOnly day) =>
        Math.Clamp((day.Year - Today.Year) * 12 + day.Month - Today.Month + Reach, 0, Count - 1);

    private DateOnly FirstOf(int index) => new DateOnly(Today.Year, Today.Month, 1).AddMonths(index - Reach);

    private void OnViewChanged()
    {
        var index = Math.Clamp((int)Math.Round(scroller.VerticalOffset / PageHeight), 0, Count - 1);
        Build(index);
        if (index != month)
        {
            var down = index < month;
            month = index;
            ShowTitle(index, roll: true, down);
        }
    }

    private void ShowTitle(int index, bool roll, bool down = false)
    {
        var first = FirstOf(index);
        var text = first.Year == Today.Year
            ? parts.Culture.DateTimeFormat.GetMonthName(first.Month)
            : first.ToDateTime(TimeOnly.MinValue).ToString("Y", parts.Culture);
        title.Text = parts.Culture.TextInfo.ToUpper(text);
        var name = first.ToDateTime(TimeOnly.MinValue).ToString("Y", parts.Culture);
        AutomationProperties.SetName(this, name);
        if (roll && animates)
        {
            SymbolMotion.Roll(title, down);
        }
    }

    /// <summary>Builds the months next to this one that aren't built yet.</summary>
    private void Build(int middle)
    {
        for (var i = Math.Max(0, middle - 1); i <= Math.Min(Count - 1, middle + 1); i++)
        {
            if (!built[i])
            {
                built[i] = true;
                pages[i].Child = Page(FirstOf(i));
            }
        }
    }

    private Grid Page(DateOnly first)
    {
        var today = CalendarParts.Today;
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        for (var c = 0; c < 7; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (var r = 0; r < 6; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
        }
        var cells = CalendarDays.MonthCells(first.Year, first.Month, parts.Culture.DateTimeFormat.FirstDayOfWeek);
        for (var i = 0; i < cells.Count && i < 42; i++)
        {
            if (cells[i] is not { } day)
            {
                continue;
            }
            var cell = Cell(day, day == today, day == selected);
            Grid.SetRow(cell, i / 7);
            Grid.SetColumn(cell, i % 7);
            grid.Children.Add(cell);
        }
        return grid;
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
        var button = new PanelButton(capsule, size: RowHeight)
        {
            Role = PanelRole.Choice,
            ShowsSelection = false,
            IsSelected = isSelected,
        };
        AutomationProperties.SetName(button, parts.LongDay(day));
        button.Click += () =>
        {
            Show(day);
            select(day);
        };
        return button;
    }
}
