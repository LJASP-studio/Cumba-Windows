using System.Numerics;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Widgets.Tray;

/// <summary>
/// Pieces the tray, clipboard, mirror and shortcuts widgets share: the Mac's WidgetHeader,
/// its system colors (dark appearance, as the panel always is) and a rounded clip.
/// </summary>
internal static class WidgetParts
{
    public static readonly Color Teal = Rgb(0x40C8E0);
    public static readonly Color Blue = Rgb(0x0A84FF);
    public static readonly Color Gray = Rgb(0x8E8E93);
    public static readonly Color Pink = Rgb(0xFF375F);
    public static readonly Color Purple = Rgb(0xBF5AF2);
    public static readonly Color Orange = Rgb(0xFF9F0A);
    public static readonly Color Indigo = Rgb(0x5E5CE6);
    public static readonly Color Red = Rgb(0xFF453A);
    public static readonly Color Green = Rgb(0x30D158);

    public static Color Rgb(uint hex) => Color.FromArgb(255, (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    public static SolidColorBrush Brush(Color color, double opacity = 1) =>
        new(Color.FromArgb((byte)Math.Round(opacity * 255), color.R, color.G, color.B));

    public static FontIcon Icon(string glyph, double size, Brush foreground) => new()
    {
        FontFamily = new FontFamily(SymbolMap.FontFamily),
        Glyph = glyph,
        FontSize = size,
        Foreground = foreground,
    };

    /// <summary>The Mac's WidgetHeader: the filled symbol and the name in the widget's color, small and semibold; anything trailing on the right.</summary>
    public static Grid Header(PanelLook look, string symbol, string title, Color color, UIElement? trailing = null)
    {
        var brush = new SolidColorBrush(color);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var icon = Icon(SymbolMap.Glyph(symbol, filled: true), look.Size(PanelLook.Caption), brush);
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        row.Children.Add(icon);
        var text = new TextBlock
        {
            Text = title,
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = brush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
        };
        AutomationProperties.SetHeadingLevel(text, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        row.Children.Add(text);
        var grid = new Grid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(row);
        if (trailing is FrameworkElement element)
        {
            element.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(element, 1);
            grid.Children.Add(element);
        }
        return grid;
    }

    /// <summary>A small round button with a glyph, in the panel's style.</summary>
    public static PanelButton GlyphButton(PanelLook look, string glyph, string label, Action click, double points = PanelLook.Caption)
    {
        var button = new PanelButton(Icon(glyph, look.Size(points), look.Secondary), size: 22) { Label = label };
        button.Click += click;
        return button;
    }

    /// <summary>
    /// Makes an element act as a plain button: a left click that's pressed and released on it
    /// runs the action. The notch never takes focus, so it reacts to the pointer only.
    /// </summary>
    public static void OnClick(UIElement element, Action click)
    {
        var pressed = false;
        element.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(element).Properties.IsLeftButtonPressed)
            {
                return;
            }
            pressed = element.CapturePointer(e.Pointer);
            e.Handled = true;
        };
        element.PointerReleased += (_, e) =>
        {
            if (!pressed)
            {
                return;
            }
            pressed = false;
            element.ReleasePointerCapture(e.Pointer);
            var point = e.GetCurrentPoint(element).Position;
            var size = element.ActualSize;
            if (point.X >= 0 && point.Y >= 0 && point.X <= size.X && point.Y <= size.Y)
            {
                e.Handled = true;
                click();
            }
        };
        element.PointerCaptureLost += (_, _) => pressed = false;
    }

    /// <summary>The top-level window an element is shown in (the notch, or Settings); zero before it's on screen.</summary>
    public static IntPtr WindowOf(UIElement element) =>
        element.XamlRoot?.ContentIslandEnvironment is { } environment
            ? Microsoft.UI.Win32Interop.GetWindowFromWindowId(environment.AppWindowId)
            : IntPtr.Zero;

    /// <summary>
    /// Clips an element and everything in it to a rounded rectangle on the compositor, as
    /// the Mac's clipShape does; it follows the element's size.
    /// </summary>
    public static void RoundClip(FrameworkElement element, float radius)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var shape = compositor.CreateRoundedRectangleGeometry();
        shape.CornerRadius = new Vector2(radius);
        shape.Size = new Vector2((float)element.ActualWidth, (float)element.ActualHeight);
        visual.Clip = compositor.CreateGeometricClip(shape);
        element.SizeChanged += (_, e) => shape.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
    }
}
