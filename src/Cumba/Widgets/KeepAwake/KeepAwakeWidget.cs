using Cumba.Core.KeepAwake;
using Cumba.Core.Localization;
using Cumba.Core.Timers;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Keep Awake widget: while on, the time left (or "On") and Turn Off; while off, a
/// moon and Turn On with the Mac's lengths in a menu. The state is app-wide
/// (<see cref="KeepAwakeService"/>); the figures here step only while the panel is open.
/// </summary>
internal sealed class KeepAwakeWidget : PanelWidget
{
    public const string Kind = "keep-awake";

    public static WidgetInfo Info { get; } = new(
        Kind, "Keep Awake", "win-keepawake-summary", "cup.and.saucer", WidgetRegistry.Rgb(0xAC, 0x8E, 0x68),
        c => new KeepAwakeWidget(c));

    private readonly WidgetContext context;
    private readonly KeepAwakeService keepAwake;
    private readonly Localizer strings;
    private readonly CountdownTicker ticker;
    private StackPanel? onGroup;
    private StackPanel? offGroup;
    private TextBlock? status;

    public KeepAwakeWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        keepAwake = context.Services.Get<KeepAwakeService>();
        ticker = new CountdownTicker(DispatcherQueue, ShowStatus);
        keepAwake.Changed += Update;
    }

    public override void Close()
    {
        keepAwake.Changed -= Update;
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
        var brown = new Microsoft.UI.Xaml.Media.SolidColorBrush(Info.Color);
        status = SmallWidgetParts.Tabular(Text(22, semibold: true));
        onGroup = new StackPanel { Spacing = 8 };
        // One unit is narrow: "1:59:59" at a large text size gets smaller rather than cut off.
        onGroup.Children.Add(new Viewbox { Child = status, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        onGroup.Children.Add(SmallWidgetParts.TextButton(look, strings["Turn Off"], keepAwake.TurnOff));
        var moon = SmallWidgetParts.Icon(look, SmallWidgetGlyphs.Moon, 17, look.Secondary);
        moon.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetAccessibilityView(moon, AccessibilityView.Raw);
        offGroup = new StackPanel { Spacing = 8 };
        offGroup.Children.Add(moon);
        offGroup.Children.Add(SmallWidgetParts.TextButton(look, strings["Turn On"], ShowLengths));
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(SmallWidgetParts.Header(look, SmallWidgetGlyphs.Cup, brown, strings["Keep Awake"]));
        stack.Children.Add(new Grid { Children = { onGroup, offGroup } });
        Children.Add(stack);
        Update();
    }

    /// <summary>The Mac's Turn On menu: 30 minutes, 1 hour, 2 hours, until turned off.</summary>
    private void ShowLengths()
    {
        var entries = KeepAwakeState.Durations
            .Select(minutes => new MenuEntry(
                minutes is { } m ? DurationText.Wide(TimeSpan.FromMinutes(m), strings.Language) : strings["Until Turned Off"],
                () => keepAwake.TurnOn(minutes)))
            .ToList();
        context.ShowMenu(entries);
    }

    private void Update()
    {
        if (onGroup is null || offGroup is null)
        {
            return;
        }
        onGroup.Visibility = keepAwake.IsOn ? Visibility.Visible : Visibility.Collapsed;
        offGroup.Visibility = keepAwake.IsOn ? Visibility.Collapsed : Visibility.Visible;
        ShowStatus();
        ticker.Set(keepAwake.EndsAt, IsOnScreen && keepAwake.IsOn);
    }

    private void ShowStatus()
    {
        if (status is not null)
        {
            status.Text = keepAwake.EndsAt is { } endsAt ? CountdownText.Format(endsAt - DateTimeOffset.UtcNow) : strings["On"];
        }
    }
}
