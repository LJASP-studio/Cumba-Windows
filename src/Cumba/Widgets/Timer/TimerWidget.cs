using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.Core.Timers;
using Cumba.Live;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Timer widget: the countdown in large figures, the presets and Start while it's
/// stopped, pause or resume and reset while it runs. The timer itself is app-wide
/// (<see cref="TimerService"/>); the figures here step only while the panel is open.
/// </summary>
internal sealed class TimerWidget : PanelWidget
{
    public const string Kind = "timer";

    public static WidgetInfo Info { get; } = new(
        Kind, "Timer", "A countdown that keeps running when the panel closes", "timer", WidgetRegistry.Rgb(0xFF, 0x9F, 0x0A),
        c => new TimerWidget(c));

    private readonly TimerService timer;
    private readonly Localizer strings;
    private readonly CountdownTicker ticker;
    private readonly List<(int Minutes, PanelButton Button, TextBlock Text)> presets = [];
    private TextBlock? countdown;
    private StackPanel? activeRow;
    private Grid? idleRow;
    private PanelButton? playPause;
    private FontIcon? playPauseIcon;
    private PanelButton? start;
    private bool? showsUnits;

    private readonly AppModel model;

    public TimerWidget(WidgetContext context)
    {
        strings = context.Strings;
        model = context.Model;
        timer = context.Services.Get<TimerService>();
        ticker = new CountdownTicker(DispatcherQueue, ShowCountdown);
        timer.Changed += Update;
    }

    public override void Close()
    {
        timer.Changed -= Update;
        ticker.Set(null, false);
    }

    protected override void OnScreenChanged() => Update();

    protected override void Render()
    {
        if (Look is null)
        {
            return;
        }
        var look = Look;
        Children.Clear();
        presets.Clear();
        showsUnits = null;
        var orange = SmallWidgetParts.ColorBrush(ThemeLook.SystemOrange);
        countdown = SmallWidgetParts.Tabular(Text(30, semibold: true));
        playPause = SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Pause, strings["Pause"], PlayOrPause, out var icon);
        playPauseIcon = icon;
        var reset = SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Reset, strings["Reset"], timer.Reset, out _);
        activeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        activeRow.Children.Add(playPause);
        activeRow.Children.Add(reset);
        idleRow = IdleRow(look);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(SmallWidgetParts.Header(look, SmallWidgetGlyphs.Timer, orange, strings["Timer"]));
        stack.Children.Add(countdown);
        stack.Children.Add(new Grid { Children = { activeRow, idleRow } });
        Children.Add(stack);
        Update();
    }

    /// <summary>The presets on the left and Start on the right.</summary>
    private Grid IdleRow(PanelLook look)
    {
        var row = new Grid { ColumnSpacing = 4 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var list = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        foreach (var minutes in CountdownTimer.PresetMinutes)
        {
            var text = SmallWidgetParts.Tabular(Text(PanelLook.Caption));
            text.Margin = new Thickness(6, 3, 6, 3);
            var button = new PanelButton(text, size: 18);
            AutomationProperties.SetName(button, strings.Format("%lldm", minutes));
            button.Click += () => timer.Select(minutes);
            presets.Add((minutes, button, text));
            list.Children.Add(button);
        }
        row.Children.Add(list);
        start = SmallWidgetParts.SymbolButton(look, SmallWidgetGlyphs.Play, strings["Start"], timer.Play, out _);
        Grid.SetColumn(start, 1);
        row.Children.Add(start);
        row.SizeChanged += (_, _) => FitPresets();
        return row;
    }

    private void PlayOrPause()
    {
        if (timer.Phase == CountdownPhase.Running)
        {
            timer.Pause();
        }
        else
        {
            timer.Play();
        }
    }

    /// <summary>Fills the views from the timer without building them again.</summary>
    private void Update()
    {
        if (countdown is null || activeRow is null || idleRow is null || playPause is null || playPauseIcon is null)
        {
            return;
        }
        var phase = timer.Phase;
        ShowCountdown();
        activeRow.Visibility = timer.IsActive ? Visibility.Visible : Visibility.Collapsed;
        idleRow.Visibility = timer.IsActive ? Visibility.Collapsed : Visibility.Visible;
        var paused = phase == CountdownPhase.Paused;
        SymbolMotion.SetGlyph(playPauseIcon, paused ? SmallWidgetGlyphs.Play : SmallWidgetGlyphs.Pause, model.Look.AnimationsEnabled);
        playPause.Label = strings[paused ? "Resume" : "Pause"];
        foreach (var (minutes, button, _) in presets)
        {
            button.Role = PanelRole.Choice;
            button.IsSelected = timer.IsSelected(minutes);
        }
        FitPresets();
        ticker.Set(timer.EndsAt, IsOnScreen && phase == CountdownPhase.Running);
    }

    private void ShowCountdown()
    {
        if (countdown is not null)
        {
            countdown.Text = timer.Phase == CountdownPhase.Finished ? strings["Done"] : CountdownText.Format(timer.Remaining);
        }
    }

    /// <summary>
    /// The presets with their unit ("5m") when they fit beside Start, the bare numbers when
    /// they don't (large text, a long unit), as the Mac's ViewThatFits picks.
    /// </summary>
    private void FitPresets()
    {
        if (idleRow is null || start is null || presets.Count == 0 || idleRow.ActualWidth <= 0)
        {
            if (showsUnits is null)
            {
                SetPresetTexts(units: true);
            }
            return;
        }
        var probe = Text(PanelLook.Caption);
        var width = start.ActualWidth + idleRow.ColumnSpacing + 2 * (presets.Count - 1);
        foreach (var (minutes, _, text) in presets)
        {
            probe.Text = strings.Format("%lldm", minutes);
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            width += probe.DesiredSize.Width + text.Margin.Left + text.Margin.Right;
        }
        SetPresetTexts(units: width <= idleRow.ActualWidth);
    }

    private void SetPresetTexts(bool units)
    {
        if (showsUnits == units)
        {
            return;
        }
        showsUnits = units;
        foreach (var (minutes, _, text) in presets)
        {
            text.Text = units ? strings.Format("%lldm", minutes) : minutes.ToString(strings.Culture);
        }
    }
}
