using System.Globalization;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Cumba.Preferences;

/// <summary>A Settings page's identity: its icon on a colored square, title and summary.</summary>
internal sealed record PageInfo(string Key, string Glyph, Color Color, string Title, string Summary);

/// <summary>
/// Building blocks of the Settings pages, in Windows 11's look: a header, section titles
/// and cards with the setting's name on the left and its control on the right.
/// </summary>
internal static partial class SettingsUi
{
    private const string StylesXaml = """
        <ResourceDictionary
          xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="CumbaCard" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource CardBackgroundFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="{ThemeResource ControlCornerRadius}" />
            <Setter Property="Padding" Value="16,10,16,10" />
            <Setter Property="MinHeight" Value="64" />
          </Style>
          <Style x:Key="CumbaSecondary" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="CumbaSection" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Margin" Value="1,24,0,8" />
          </Style>
          <Style x:Key="CumbaChoice" TargetType="Border">
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="10" />
          </Style>
          <SolidColorBrush x:Key="CumbaSelectedStroke" Color="{ThemeResource SystemAccentColor}" />
        </ResourceDictionary>
        """;

    private static ResourceDictionary? styles;

    public static ResourceDictionary Styles
    {
        get
        {
            if (styles is null)
            {
                styles = (ResourceDictionary)XamlReader.Load(StylesXaml);
                Application.Current.Resources.MergedDictionaries.Add(styles);
            }
            return styles;
        }
    }

    public static Style Style(string key) => (Style)Styles[key];

    /// <summary>The top of a page: its icon, title and what it's for, as on the Mac.</summary>
    public static StackPanel Header(PageInfo info)
    {
        var icon = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(13),
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = Lighter(info.Color), Offset = 0 },
                    new GradientStop { Color = info.Color, Offset = 1 },
                },
            },
            Child = new FontIcon
            {
                FontFamily = new FontFamily(SymbolMap.FontFamily),
                Glyph = info.Glyph,
                FontSize = 28,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            },
        };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var header = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
        header.Children.Add(new Border { Child = icon, HorizontalAlignment = HorizontalAlignment.Center });
        header.Children.Add(new TextBlock
        {
            Text = info.Title,
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        header.Children.Add(new TextBlock
        {
            Text = info.Summary,
            Style = Style("CumbaSecondary"),
            FontSize = 13,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = 520,
        });
        return header;
    }

    private static Color Lighter(Color color) => Color.FromArgb(255,
        (byte)(color.R + (255 - color.R) * 0.25), (byte)(color.G + (255 - color.G) * 0.25), (byte)(color.B + (255 - color.B) * 0.25));

    public static TextBlock Section(string title) => new() { Text = title, Style = Style("CumbaSection") };

    public static TextBlock Secondary(string text) => new() { Text = text, Style = Style("CumbaSecondary") };

    /// <summary>A card: the name (and a line under it) on the left, the control on the right.</summary>
    /// <param name="glyph">A Segoe Fluent Icons symbol before the title, as the Mac's labels with an image.</param>
    public static Border Card(string title, UIElement? control, string? description = null, string? glyph = null)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        var titleText = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap };
        if (glyph is null)
        {
            text.Children.Add(titleText);
        }
        else
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(new FontIcon { FontFamily = new FontFamily(NotchPanel.SymbolMap.FontFamily), Glyph = glyph, FontSize = 16 });
            row.Children.Add(titleText);
            text.Children.Add(row);
        }
        if (description is not null)
        {
            text.Children.Add(Secondary(description));
        }
        grid.Children.Add(text);
        if (control is FrameworkElement element)
        {
            element.VerticalAlignment = VerticalAlignment.Center;
            // A slider row names its slider, so screen readers say what it changes.
            var named = element is Panel row ? row.Children.OfType<Control>().LastOrDefault() ?? element : element;
            AutomationProperties.SetName(named, title);
            Grid.SetColumn(element, 1);
            grid.Children.Add(element);
        }
        return new Border { Style = Style("CumbaCard"), Child = grid, Tag = title };
    }

    /// <summary>A card around content of its own, such as a grid of choices.</summary>
    public static Border Box(UIElement content) => new() { Style = Style("CumbaCard"), Child = content, Padding = new Thickness(16) };

    /// <summary>Cards of one section, 4 apart, as in Windows Settings.</summary>
    public static StackPanel Stack(params UIElement[] children)
    {
        var stack = new StackPanel { Spacing = 4 };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }
        return stack;
    }

    public static ToggleSwitch Toggle(bool on, Action<bool> changed)
    {
        // The template keeps room after the switch for its On/Off text, which these have none
        // of; the negative margin lines the switch up with the other controls' right edge.
        var toggle = new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0, Margin = new Thickness(0, 0, -13, 0) };
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        return toggle;
    }

    public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed)
    {
        var combo = new ComboBox { MinWidth = 180 };
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }
        combo.SelectedIndex = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                changed(combo.SelectedIndex);
            }
        };
        return combo;
    }

    /// <summary>A slider with its value written next to it; <paramref name="dragging"/> hears the pointer.</summary>
    public static StackPanel Slider(
        double min, double max, double step, double value, Func<double, string> format, Action<double> changed,
        Action<bool>? dragging = null)
    {
        var label = new TextBlock
        {
            Text = format(value),
            MinWidth = 64,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            StepFrequency = step,
            Value = value,
            Width = 220,
            IsThumbToolTipEnabled = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, e) =>
        {
            label.Text = format(e.NewValue);
            changed(e.NewValue);
        };
        if (dragging is not null)
        {
            slider.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => dragging(true)), true);
            slider.AddHandler(UIElement.PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => dragging(false)), true);
            slider.AddHandler(UIElement.PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => dragging(false)), true);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(label);
        row.Children.Add(slider);
        return row;
    }

    /// <summary>A swatch that opens a color picker; no alpha, as on the Mac.</summary>
    public static ColorButton ColorButton(HexColor color, Action<HexColor> changed) => new(color, changed);

    public static string Number(double value, int digits, CultureInfo culture) =>
        value.ToString("N" + digits.ToString(CultureInfo.InvariantCulture), culture);

    /// <summary>Seconds, abbreviated as in the language (the Mac's measurement format, CLDR units).</summary>
    public static string Seconds(double value, string language, CultureInfo culture)
    {
        var number = Number(value, 2, culture);
        return language switch
        {
            "tr" => $"{number}\u00A0sn",
            "en" => $"{number}\u00A0sec",
            _ => $"{number}\u00A0s",
        };
    }
}

/// <summary>A swatch that opens a color picker. <see cref="Set"/> shows a color without reporting it.</summary>
internal sealed class ColorButton : Button
{
    private readonly Border swatch;
    private readonly ColorPicker picker;
    private bool setting;

    public ColorButton(HexColor color, Action<HexColor> changed)
    {
        swatch = new Border
        {
            Width = 40,
            Height = 20,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(color.ToColor(1)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)),
            BorderThickness = new Thickness(1),
        };
        picker = new ColorPicker
        {
            Color = color.ToColor(1),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            IsColorSliderVisible = true,
            IsColorPreviewVisible = false,
        };
        picker.ColorChanged += (_, e) =>
        {
            swatch.Background = new SolidColorBrush(e.NewColor);
            if (!setting)
            {
                changed(new HexColor(e.NewColor.R, e.NewColor.G, e.NewColor.B));
            }
        };
        Content = swatch;
        Padding = new Thickness(6);
        Flyout = new Flyout { Content = picker, Placement = FlyoutPlacementMode.Left };
    }

    public void Set(HexColor color)
    {
        setting = true;
        try
        {
            picker.Color = color.ToColor(1);
            swatch.Background = new SolidColorBrush(color.ToColor(1));
        }
        finally
        {
            setting = false;
        }
    }
}
