using Cumba.Core.Localization;
using Cumba.Core.Pomodoro;
using Cumba.Core.Timers;
using Cumba.Notch;
using Cumba.Live;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Pomodoro card: the round and the set's four dots, its countdown, start or pause,
/// skip and reset, and today's count. The rounds themselves are app-wide
/// (<see cref="PomodoroService"/>); the figures here step only while the panel is open.
/// </summary>
internal sealed class PomodoroWidget : PanelWidget
{
    public const string Kind = "pomodoro";

    public static WidgetInfo Info { get; } = new(
        Kind, "Pomodoro", "Focus rounds with short and long breaks, counted per day", "target", WidgetRegistry.Rgb(0xFF, 0x45, 0x3A),
        c => new PomodoroWidget(c), Preferences.PomodoroSettings.Build);

    private const double ButtonSpacing = 6;

    private readonly PomodoroService pomodoro;
    private readonly Localizer strings;
    private readonly CountdownTicker ticker;
    private readonly List<Ellipse> dots = [];
    private FontIcon? roundIcon;
    private TextBlock? roundName;
    private Grid? header;
    private StackPanel? dotsPanel;
    private TextBlock? countdown;
    private Grid? bottom;
    private StackPanel? controls;
    private PanelButton? playPause;
    private FontIcon? playPauseIcon;
    private TextBlock? today;
    private StackPanel? column;

    private readonly AppModel model;

    public PomodoroWidget(WidgetContext context)
    {
        strings = context.Strings;
        model = context.Model;
        pomodoro = context.Services.Get<PomodoroService>();
        ticker = new CountdownTicker(DispatcherQueue, ShowCountdown);
        pomodoro.Changed += Update;
    }

    public override void Close()
    {
        pomodoro.Changed -= Update;
        ticker.Set(null, false);
    }

    protected override void OnScreenChanged() => Update();

    /// <summary>As the Mac's: a long translation of the count below makes the panel taller.</summary>
    public override double? PreferredContentHeight(double width) => NaturalHeight(width);

    protected override void Render()
    {
        if (Look is null)
        {
            return;
        }
        var look = Look;
        Children.Clear();
        dots.Clear();
        roundIcon = SmallWidgetParts.Icon(look, SmallWidgetGlyphs.Focus, PanelLook.Caption, look.Secondary);
        AutomationProperties.SetAccessibilityView(roundIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        roundName = Text(PanelLook.Caption, look.Secondary);
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(roundIcon);
        label.Children.Add(roundName);
        dotsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < PomodoroRounds.RoundsPerSet; i++)
        {
            var dot = new Ellipse { Width = 6, Height = 6 };
            dots.Add(dot);
            dotsPanel.Children.Add(dot);
        }
        header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(label);
        Grid.SetColumn(dotsPanel, 1);
        header.Children.Add(dotsPanel);
        header.SizeChanged += (_, _) => FitHeader();

        countdown = SmallWidgetParts.Tabular(Text(30, semibold: true));

        playPause = SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Play, strings["Start"], PlayOrPause, out var icon);
        playPauseIcon = icon;
        controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = ButtonSpacing };
        controls.Children.Add(playPause);
        controls.Children.Add(SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Skip, strings["Skip"], pomodoro.Skip, out _));
        controls.Children.Add(SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Reset, strings["Reset"], pomodoro.Reset, out _));
        today = SmallWidgetParts.Tabular(Text(PanelLook.Caption, look.Secondary));
        today.VerticalAlignment = VerticalAlignment.Center;
        bottom = new Grid();
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bottom.Children.Add(controls);
        bottom.Children.Add(today);
        bottom.SizeChanged += (_, _) => FitToday();

        column = new StackPanel { Spacing = 8 };
        column.Children.Add(header);
        column.Children.Add(countdown);
        column.Children.Add(bottom);
        Children.Add(column);
        PlaceToday(beside: true);
        Update();
    }

    private void PlayOrPause()
    {
        if (pomodoro.IsRunning)
        {
            pomodoro.Pause();
        }
        else
        {
            pomodoro.Play();
        }
    }

    /// <summary>A break glows green on the card, as on the Mac.</summary>
    public override Windows.UI.Color? CardTint =>
        PomodoroRounds.IsBreak(pomodoro.Round) ? Cumba.Core.Themes.ThemeLook.SystemGreen.ToColor() : null;

    /// <summary>Fills the views from the rounds without building them again.</summary>
    private void Update()
    {
        if (Look is null || roundIcon is null || roundName is null || dotsPanel is null || playPause is null || playPauseIcon is null || today is null)
        {
            return;
        }
        var round = pomodoro.Round;
        CardTintMayHaveChanged();
        roundIcon.Glyph = PomodoroService.Glyph(round);
        roundName.Text = strings[PomodoroService.NameKey(round)];
        for (var i = 0; i < dots.Count; i++)
        {
            dots[i].Fill = i < pomodoro.FinishedInSet ? Look.Accent : PanelLook.White(0.1);
        }
        AutomationProperties.SetName(dotsPanel, strings.Format("%lld of %lld rounds", pomodoro.FinishedInSet, PomodoroRounds.RoundsPerSet));
        var running = pomodoro.IsRunning;
        SymbolMotion.SetGlyph(playPauseIcon, running ? SmallWidgetGlyphs.Pause : SmallWidgetGlyphs.Play, model.Look.AnimationsEnabled);
        playPause.Label = strings[running ? "Pause" : "Start"];
        today.Text = strings.Format("Today: %lld", pomodoro.FinishedToday);
        ShowCountdown();
        FitHeader();
        FitToday();
        ticker.Set(pomodoro.EndsAt, IsOnScreen && running);
    }

    private void ShowCountdown()
    {
        if (countdown is not null)
        {
            countdown.Text = CountdownText.Format(pomodoro.Remaining);
        }
    }

    /// <summary>A long round name drops its symbol before it would be cut off (the Mac's ViewThatFits).</summary>
    private void FitHeader()
    {
        if (header is null || roundIcon is null || roundName is null || header.ActualWidth <= 0)
        {
            return;
        }
        // The glyph is about as wide as its size; the dots are four of 6 with 4 between.
        const double dotsWidth = PomodoroRounds.RoundsPerSet * 6 + (PomodoroRounds.RoundsPerSet - 1) * 4;
        var full = roundIcon.FontSize + 4 + TextWidth(roundName) + header.ColumnSpacing + dotsWidth;
        roundIcon.Visibility = full <= header.ActualWidth ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Today's count beside the buttons, or under them when it doesn't fit there (a long translation, large text).</summary>
    private void FitToday()
    {
        if (bottom is null || controls is null || today is null || bottom.ActualWidth <= 0)
        {
            return;
        }
        PlaceToday(controls.ActualWidth + ButtonSpacing + TextWidth(today) <= bottom.ActualWidth);
    }

    private void PlaceToday(bool beside)
    {
        if (today is null)
        {
            return;
        }
        Grid.SetRow(today, beside ? 0 : 1);
        Grid.SetColumn(today, beside ? 2 : 0);
        Grid.SetColumnSpan(today, beside ? 1 : 3);
        today.Margin = new Thickness(0, beside ? 0 : 2, 0, 0);
        // The Mac makes the panel taller for the line under the buttons; this panel keeps its
        // height, so the card tightens up instead: less spacing and a slightly smaller countdown.
        if (column is not null && countdown is not null && Look is { } look)
        {
            column.Spacing = beside ? 8 : 3;
            countdown.FontSize = look.Size(beside ? 30 : 26);
        }
    }

    /// <summary>The width a text wants on one line, measured on a copy so the panel's layout isn't disturbed.</summary>
    private static double TextWidth(TextBlock text)
    {
        var probe = SmallWidgetParts.Tabular(new TextBlock
        {
            Text = text.Text,
            FontSize = text.FontSize,
            FontFamily = text.FontFamily,
            FontWeight = text.FontWeight,
        });
        probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }
}
