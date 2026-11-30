using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>Segoe Fluent Icons glyphs for the Mac's SF Symbols in the Battery, Timer, Pomodoro, Keep Awake and System widgets.</summary>
internal static class SmallWidgetGlyphs
{
    /// <summary>"timer": Stopwatch, as in SymbolMap.</summary>
    public const string Timer = "";
    /// <summary>"play.fill", "pause.fill": as the media widget's.</summary>
    public const string Play = "";
    public const string Pause = "";
    /// <summary>"arrow.counterclockwise": UpdateRestore.</summary>
    public const string Reset = "";
    /// <summary>"forward.end.fill": as the media widget's Next.</summary>
    public const string Skip = "";
    /// <summary>"target": Bullseye.</summary>
    public const string Focus = "";
    /// <summary>"leaf": Leaf.</summary>
    public const string Break = "";
    /// <summary>"cup.and.saucer": Cafe.</summary>
    public const string Cup = "";
    /// <summary>"moon.zzz": QuietHours, the moon of Windows' do not disturb.</summary>
    public const string Moon = "";
    /// <summary>"bolt.fill": LightningBolt.</summary>
    public const string Bolt = "";
    /// <summary>"cpu": CPU.</summary>
    public const string Cpu = "";

    /// <summary>The Mac's battery symbols: BatteryCharging10 with the bolt, else Battery0 to Battery10 near the Mac's step.</summary>
    public static string Battery(string symbol) => symbol switch
    {
        "battery.100percent.bolt" => "",
        "battery.100percent" => "",
        "battery.75percent" => "",
        "battery.50percent" => "",
        "battery.25percent" => "",
        _ => "",
    };
}

/// <summary>Views the small widgets share, in the Mac's look: the header, symbols, labels and buttons.</summary>
internal static class SmallWidgetParts
{
    public static SolidColorBrush ColorBrush(HexColor color) => new(color.ToColor());

    /// <summary>
    /// The Mac's WidgetHeader: the widget's symbol and name in its own color, caption semibold,
    /// and anything trailing on the right. In a one-unit widget a long name (Keep Awake in
    /// Spanish or French) takes a second line rather than being cut off.
    /// </summary>
    public static Grid Header(PanelLook look, string glyph, Brush color, string title, FrameworkElement? trailing = null)
    {
        var row = new Grid { ColumnSpacing = 5 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = Icon(look, glyph, PanelLook.Caption, color);
        // On the first line's middle, also when the name wraps.
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, look.Size(PanelLook.Caption) * 0.2, 0, 0);
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        row.Children.Add(icon);
        var name = Label(look, PanelLook.Caption, color, semibold: true);
        name.Text = title;
        name.TextWrapping = TextWrapping.WrapWholeWords;
        name.MaxLines = 2;
        name.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        if (trailing is not null)
        {
            // Only with something trailing: an empty column would still take the spacing.
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            trailing.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(trailing, 2);
            row.Children.Add(trailing);
        }
        return row;
    }

    public static FontIcon Icon(PanelLook look, string glyph, double points, Brush brush) => new()
    {
        FontFamily = new FontFamily(SymbolMap.FontFamily),
        Glyph = glyph,
        FontSize = look.Size(points),
        Foreground = brush,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>One line of text in the panel's font, as PanelWidget makes it.</summary>
    public static TextBlock Label(PanelLook look, double points, Brush brush, bool semibold = false) => new()
    {
        FontSize = look.Size(points),
        FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
        Foreground = brush,
        FontWeight = semibold ? FontWeights.SemiBold : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
        MaxLines = 1,
    };

    /// <summary>Figures of one width, so a count or a countdown doesn't jitter (the Mac's monospacedDigit).</summary>
    public static TextBlock Tabular(TextBlock text)
    {
        Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        return text;
    }

    /// <summary>The Mac's controlButton: a round symbol button, drawn as selected.</summary>
    public static PanelButton SymbolButton(PanelLook look, string glyph, string label, Action click, out FontIcon icon, double size = 26)
    {
        icon = Icon(look, glyph, PanelLook.Body, look.Foreground);
        var button = new PanelButton(icon, size) { Label = label, IsSelected = true };
        button.Click += click;
        return button;
    }

    /// <summary>A small text button (the Mac's .controlSize(.small)): "Turn On", "Turn Off".</summary>
    public static PanelButton TextButton(PanelLook look, string text, Action click)
    {
        var label = Label(look, PanelLook.Callout, look.Foreground, semibold: true);
        label.Text = text;
        label.Margin = new Thickness(10, 3, 10, 3);
        var button = new PanelButton(label, size: 22) { Label = text, IsSelected = true, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += click;
        return button;
    }
}
