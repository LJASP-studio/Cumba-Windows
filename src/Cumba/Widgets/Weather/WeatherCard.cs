using System.Globalization;
using Cumba.Core.Input;
using Cumba.Core.Localization;
using Cumba.Core.Weather;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// The forecast in the style of the Mac's card (after Apple's Weather widget): a sky-colored
/// card with the place, the temperature and the next five days. Clicking a day shows that
/// day; alone in its tab it adds the hours, which scroll sideways six at a time.
/// </summary>
internal sealed class WeatherCard
{
    private static readonly SolidColorBrush White = new(Microsoft.UI.Colors.White);

    /// <summary>Kept across the card's rebuilds, so a touchpad's small deltas add up.</summary>
    private static readonly WheelSteps HourWheel = new();

    private readonly PanelLook look;
    private readonly Localizer strings;
    private readonly WeatherPlace place;
    private readonly WeatherForecast forecast;
    private readonly bool isCurrentLocation;
    private readonly bool detailed;
    private readonly DateOnly? picked;
    private readonly Action<DateOnly?> pick;
    /// <summary>The card's color behind the rows, set as the card is built.</summary>
    private Windows.UI.Color rowSky;

    private WeatherCard(PanelLook look, Localizer strings, WeatherPlace place, WeatherForecast forecast, bool isCurrentLocation,
        bool detailed, DateOnly? picked, Action<DateOnly?> pick)
    {
        this.look = look;
        this.strings = strings;
        this.place = place;
        this.forecast = forecast;
        this.isCurrentLocation = isCurrentLocation;
        this.detailed = detailed;
        this.picked = picked;
        this.pick = pick;
    }

    /// <param name="picked">A coming day picked from the row; null shows now.</param>
    public static Border Build(PanelLook look, Localizer strings, WeatherPlace place, WeatherForecast forecast, bool isCurrentLocation,
        bool detailed, DateOnly? picked, Action<DateOnly?> pick) =>
        new WeatherCard(look, strings, place, forecast, isCurrentLocation, detailed, picked, pick).Card();

    private CultureInfo Culture => strings.Culture;

    private Border Card()
    {
        var day = forecast.Days.FirstOrDefault(d => d.Date == picked);
        var code = day?.Code ?? forecast.Code;
        var isDay = day is null ? forecast.IsDay : true;
        var condition = WeatherRules.Condition(code, isDay);
        var (top, bottom) = WeatherRules.Sky(code, isDay);
        rowSky = Mix(top.ToColor(), bottom.ToColor(), 0.85);

        // Name and arrow in one line that ends in "…" when the column is short, like the Mac's
        // lineLimit(1); a plain row of the two was cut off mid-letter instead.
        var title = Label(day is null ? place.Name : Culture.DateTimeFormat.GetDayName(day.Date.DayOfWeek), PanelLook.Callout, FontWeights.SemiBold);
        if (isCurrentLocation && day is null)
        {
            title.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u2009" });
            title.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
            {
                Text = "\uE81D",
                FontFamily = new FontFamily(SymbolMap.FontFamily),
                FontSize = look.Size(9),
            });
        }
        var temperature = Label(WeatherRules.Degrees(day?.High ?? forecast.Temperature), 34, FontWeights.Light);
        temperature.TextTrimming = TextTrimming.None;
        // Shrinks rather than cuts off in a narrow column, like the Mac's minimum scale factor,
        // and in a short panel, so the day row below always shows its temperatures.
        var left = new Grid();
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        left.Children.Add(title);
        var big = new Viewbox
        {
            Child = temperature,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Grid.SetRow(big, 1);
        left.Children.Add(big);

        var right = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        var icon = WeatherGlyphs.Icon(condition, look.Size(PanelLook.Title3) * 1.2, Mix(top.ToColor(), bottom.ToColor(), 0.15));
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(icon);
        var conditionText = Label(strings[condition.TextKey], PanelLook.Caption, FontWeights.Medium);
        conditionText.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(conditionText);
        if ((day?.High ?? forecast.High) is { } high && (day?.Low ?? forecast.Low) is { } low)
        {
            var range = Label(strings.Format("H:%@ L:%@", WeatherRules.Degrees(high), WeatherRules.Degrees(low)), PanelLook.Caption, FontWeights.Normal);
            range.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(new Viewbox { Child = range, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right });
        }

        var head = new Grid { ColumnSpacing = 6 };
        // The name keeps its width while the high and low can shrink to 80 % (the Mac's minimum
        // scale factor); past that the name ends in "…".
        head.SizeChanged += (_, e) =>
        {
            var unlimited = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            title.Measure(unlimited);
            right.MaxWidth = double.PositiveInfinity;
            right.Measure(unlimited);
            var natural = right.DesiredSize.Width;
            var room = e.NewSize.Width - head.ColumnSpacing - title.DesiredSize.Width;
            right.MaxWidth = Math.Max(natural * 0.8, Math.Min(natural, room));
        };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(left);
        // In a short panel the symbol, condition and range shrink together rather than lose the range.
        var rightBox = new Viewbox
        {
            Child = right,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Grid.SetColumn(rightBox, 1);
        head.Children.Add(rightBox);

        // The Mac's 6 above and below a flexible spacer: at least 12 between the head and the
        // rows. The head takes what the rows leave.
        var body = new Grid { RowSpacing = 12 };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.VerticalAlignment = VerticalAlignment.Stretch;
        body.Children.Add(head);
        var rows = detailed ? HoursAndDays() : DayRow();
        Grid.SetRow(rows, 1);
        body.Children.Add(rows);

        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(12),
            Child = body,
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = top.ToColor(), Offset = 0 },
                    new GradientStop { Color = bottom.ToColor(), Offset = 1 },
                },
            },
        };
        // The place (and the arrow's "Current location"), then the day shown: now, or the picked day.
        var where = isCurrentLocation ? $"{place.Name}, {strings["Current location"]}" : place.Name;
        AutomationProperties.SetName(card, day is null
            ? $"{where}, {WeatherRules.Degrees(forecast.Temperature)}, {strings[condition.TextKey]}"
            : $"{where}, {Culture.DateTimeFormat.GetDayName(day.Date.DayOfWeek)}, {temperature.Text}, {strings[condition.TextKey]}");
        return card;
    }

    /// <summary>Alone in its tab: the hours, a thin line, then the days.</summary>
    private Grid HoursAndDays()
    {
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(HourRow());
        var line = new Border { Width = 1, Height = 44, Background = PanelLook.White(0.25), VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetColumn(line, 1);
        grid.Children.Add(line);
        var days = DayRow();
        Grid.SetColumn(days, 2);
        grid.Children.Add(days);
        return grid;
    }

    /// <summary>The picked day's hours, or the next 24 from now, six to a view.</summary>
    private ScrollViewer HourRow()
    {
        var hours = picked is { } day
            ? forecast.Hours.Where(h => DateOnly.FromDateTime(h.Time.DateTime) == day).ToList()
            : forecast.Hours.Take(24).ToList();
        var format = Culture.DateTimeFormat.ShortTimePattern.Contains('H') ? "HH" : "hh tt";
        var names = new List<TextBlock>();
        // Comes to rest on a column, as the Mac's view-aligned scrolling.
        var row = new StackPanel { Orientation = Orientation.Horizontal, AreScrollSnapPointsRegular = true };
        for (var i = 0; i < hours.Count; i++)
        {
            var hour = hours[i];
            var label = i == 0 && picked is null ? strings["Now"] : hour.Time.DateTime.ToString(format, Culture);
            row.Children.Add(Column(label, WeatherRules.Condition(hour.Code, hour.IsDay), WeatherRules.Degrees(hour.Temperature), rowSky, names));
        }
        var scroll = new ScrollViewer
        {
            Content = row,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalSnapPointsType = SnapPointsType.Mandatory,
            HorizontalSnapPointsAlignment = Microsoft.UI.Xaml.Controls.Primitives.SnapPointsAlignment.Near,
        };
        scroll.SizeChanged += (_, e) =>
        {
            var width = Math.Max(1, e.NewSize.Width / 6);
            foreach (var column in row.Children.OfType<FrameworkElement>())
            {
                column.Width = width;
            }
            FitNames(names, width - 2);
        };
        // The wheel moves the hours sideways, one column a notch.
        scroll.AddHandler(UIElement.PointerWheelChangedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            var delta = e.GetCurrentPoint(scroll).Properties.MouseWheelDelta;
            var steps = HourWheel.Add(delta, DateTimeOffset.UtcNow);
            var step = scroll.ActualWidth / 6;
            if (steps != 0)
            {
                scroll.ChangeView(Math.Max(0, scroll.HorizontalOffset - steps * step), null, null);
            }
            e.Handled = true;
        }), handledEventsToo: true);
        return scroll;
    }

    /// <summary>The next five days; clicking one shows it, clicking it again goes back to now.</summary>
    private Grid DayRow()
    {
        var grid = new Grid();
        var days = forecast.Days.Skip(1).Take(5).ToList();
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var isPicked = day.Date == picked;
            var column = Column(
                Culture.DateTimeFormat.GetAbbreviatedDayName(day.Date.DayOfWeek),
                WeatherRules.Condition(day.Code, true),
                day.High is { } high ? WeatherRules.Degrees(high) : "–",
                isPicked ? Mix(rowSky, Microsoft.UI.Colors.White, 0.2) : rowSky);
            column.Padding = new Thickness(0, 2, 0, 2);
            var back = new Grid();
            back.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = isPicked ? PanelLook.White(0.2) : PanelLook.Clear });
            back.Children.Add(column);
            // Narrator hears the picked day as selected, as VoiceOver does on the Mac.
            var button = new PanelButton(back)
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Role = PanelRole.Choice,
                ShowsSelection = false,
                IsSelected = isPicked,
            };
            // A name without a tooltip: the column already shows the day, as on the Mac.
            AutomationProperties.SetName(button, Culture.DateTimeFormat.GetDayName(day.Date.DayOfWeek));
            // PanelButton centers its content; the picked day's fill spans the column.
            back.HorizontalAlignment = HorizontalAlignment.Stretch;
            back.VerticalAlignment = VerticalAlignment.Stretch;
            button.Click += () => pick(isPicked ? null : day.Date);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(button, i);
            grid.Children.Add(button);
        }
        return grid;
    }

    /// <summary>One hour or day: its name, the condition's symbol and a temperature.</summary>
    /// <param name="names">Collects the name labels, for <see cref="FitNames"/>.</param>
    private StackPanel Column(string label, WeatherCondition condition, string value, Windows.UI.Color sky, List<TextBlock>? names = null)
    {
        var column = new StackPanel { Spacing = 3 };
        var name = Label(label, 9, FontWeights.Medium);
        name.Opacity = 0.85;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        names?.Add(name);
        column.Children.Add(name);
        var icon = WeatherGlyphs.Icon(condition, look.Size(14), sky);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        column.Children.Add(icon);
        var temperature = Label(value, PanelLook.Caption, FontWeights.Medium);
        temperature.HorizontalAlignment = HorizontalAlignment.Center;
        column.Children.Add(temperature);
        AutomationProperties.SetName(column, $"{label}, {strings[condition.TextKey]}, {value}");
        return column;
    }

    /// <summary>
    /// The hours' names all shrink alike until the widest fits its column, down to 70 % (the
    /// Mac's minimum scale factor), past which it ends in "…". The line keeps its height.
    /// </summary>
    private void FitNames(List<TextBlock> names, double room)
    {
        if (names.Count == 0 || room <= 0)
        {
            return;
        }
        var size = look.Size(9);
        var unlimited = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        var widest = 0.0;
        foreach (var name in names)
        {
            name.FontSize = size;
            name.Measure(unlimited);
            widest = Math.Max(widest, name.DesiredSize.Width);
        }
        if (widest <= room)
        {
            return;
        }
        var fitted = Math.Max(size * 0.7, size * room / widest);
        foreach (var name in names)
        {
            name.FontSize = fitted;
        }
    }

    private TextBlock Label(string text, double points, Windows.UI.Text.FontWeight weight)
    {
        var label = FeedWidgetParts.Label(look, text, points, White, weight);
        // Lines as tall as the Mac's (1.2 em): Windows fonts' taller default lines pushed the
        // day row's temperatures out of the card.
        label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        label.LineHeight = Math.Ceiling(label.FontSize * 1.2);
        AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
        return label;
    }

    /// <summary>A blend of two colors, t of the way from a to b.</summary>
    private static Windows.UI.Color Mix(Windows.UI.Color a, Windows.UI.Color b, double t) => Windows.UI.Color.FromArgb(255,
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
}
