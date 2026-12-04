using Cumba.Core.Battery;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.Core.Timers;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Battery widget: the charge in large figures (with a green bolt while charging),
/// the battery's level symbol, red at 20% or less, and the time to full or left. A PC
/// without a battery says so. The readings come from <see cref="BatteryService"/>.
/// </summary>
internal sealed class BatteryWidget : PanelWidget
{
    public const string Kind = "battery";

    public static WidgetInfo Info { get; } = new(
        Kind, "Battery", "Charge level, charging and time left", "battery.75percent", WidgetRegistry.Rgb(0x30, 0xD1, 0x58),
        c => new BatteryWidget(c));

    private readonly BatteryService battery;
    private readonly Localizer strings;

    public BatteryWidget(WidgetContext context)
    {
        strings = context.Strings;
        battery = context.Services.Get<BatteryService>();
        battery.Changed += Render;
    }

    public override void Close() => battery.Changed -= Render;

    /// <summary>A time left that wraps to a second line makes the panel a little taller rather than get cut off.</summary>
    public override double? PreferredContentHeight(double width) => NaturalHeight(width);

    /// <summary>Built again on each change: the battery changes a few times an hour at most.</summary>
    protected override void Render()
    {
        if (Look is null)
        {
            return;
        }
        PreferredHeightMayHaveChanged();
        var look = Look;
        Children.Clear();
        var green = SmallWidgetParts.ColorBrush(ThemeLook.SystemGreen);
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(SmallWidgetParts.Header(look, SmallWidgetGlyphs.Battery("battery.75percent"), green, strings["Battery"]));
        if (battery.Reading is { } reading)
        {
            var percent = SmallWidgetParts.Tabular(Text(26, semibold: true));
            percent.Text = (reading.Percent / 100.0).ToString("P0", strings.Culture);
            var charge = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            charge.Children.Add(percent);
            if (reading.IsCharging)
            {
                var bolt = SmallWidgetParts.Icon(look, SmallWidgetGlyphs.Bolt, PanelLook.Body, green);
                AutomationProperties.SetAccessibilityView(bolt, AccessibilityView.Raw);
                charge.Children.Add(bolt);
            }
            // "%100" and its bolt don't fit one unit at a large text size: smaller rather than "%10".
            stack.Children.Add(new Viewbox { Child = charge, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });

            var level = SmallWidgetParts.Icon(
                look, SmallWidgetGlyphs.Battery(BatteryRules.Symbol(reading)), 17,
                BatteryRules.IsLow(reading.Percent) ? SmallWidgetParts.ColorBrush(ThemeLook.SystemRed) : look.Foreground);
            level.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetAccessibilityView(level, AccessibilityView.Raw);
            stack.Children.Add(level);

            if (reading.Remaining is { } remaining)
            {
                var time = DurationText.Abbreviated(remaining, strings.Language);
                var left = Text(PanelLook.Caption, look.Secondary).With(strings.Format(reading.IsCharging ? "%@ to full" : "%@ left", time));
                // One unit is narrow: "Dolmasına 1 sa 25 dk" takes two lines rather than losing the time.
                left.TextWrapping = TextWrapping.WrapWholeWords;
                left.MaxLines = 2;
                stack.Children.Add(left);
            }
        }
        else if (battery.HasRead)
        {
            var none = Text(PanelLook.Body, look.Secondary).With(strings["win-battery-none"]);
            // As on the Mac it wraps as far as it needs (Spanish says "Este equipo no tiene batería").
            none.TextWrapping = TextWrapping.WrapWholeWords;
            none.MaxLines = 4;
            stack.Children.Add(none);
        }
        Children.Add(stack);
    }
}
