using Cumba.Core.Clipboard;
using Cumba.Core.Tray;
using Cumba.NotchPanel;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Widgets.ClipHistory;

/// <summary>How one card is drawn: its text, size and state, worked out by the widget.</summary>
internal sealed record ClipCardModel(
    ClipItem Item, string Title, string Time, double Width, bool StacksTime, bool IsCopied, ImageSource? Thumbnail, ImageSource? AppIcon);

/// <summary>
/// One copied item as the Mac's card: the kind and when on a colored band at the top, a
/// preview below. A click copies it again; a right-click asks for its menu.
/// </summary>
internal sealed partial class ClipCard : Grid, IPanelActions
{
    private const double Radius = 12;

    private readonly bool isCopied;
    private bool isHovered;
    private bool isPressed;

    public ClipCard(ClipCardModel model, PanelLook look, string copyAgain, string copied)
    {
        isCopied = model.IsCopied;
        Width = model.Width;
        BorderThickness = new Thickness(1);
        BorderBrush = isCopied ? WidgetParts.Brush(WidgetParts.Green, 0.8) : PanelLook.White(0.08);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(Band(model, look));
        var preview = Preview(model, look);
        SetRow(preview, 1);
        Children.Add(preview);
        if (isCopied)
        {
            Children.Add(CopiedMark());
        }
        WidgetParts.RoundClip(this, (float)Radius);
        CornerRadius = new CornerRadius(Radius);
        ToolTipService.SetToolTip(this, copyAgain);
        AutomationProperties.SetName(this, Describe(model));
        if (isCopied)
        {
            AutomationProperties.SetItemStatus(this, copied);
        }
        Update();
        PointerEntered += (_, _) => Set(hovered: true);
        PointerExited += (_, _) => Set(hovered: false, pressed: false);
        PointerCanceled += (_, _) => Set(pressed: false);
        PointerCaptureLost += (_, _) => Set(pressed: false);
        PointerPressed += OnPressed;
        PointerReleased += OnReleased;
    }

    public event Action? Click;

    /// <summary>A right-click: the widget shows the card's menu.</summary>
    public event Action? MenuRequested;

    Action? IPanelActions.Invoke => () => Click?.Invoke();

    Action? IPanelActions.OpenMenu => () => MenuRequested?.Invoke();

    PanelRole IPanelActions.Role => PanelRole.Plain;

    bool IPanelActions.IsOn => false;

    bool IPanelActions.CanAct => true;

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new PanelPeer(this, this);

    public static Color KindColor(ClipKind kind) => kind switch
    {
        ClipKind.Link => WidgetParts.Blue,
        ClipKind.Image => WidgetParts.Purple,
        ClipKind.Files => WidgetParts.Orange,
        ClipKind.Screenshot => WidgetParts.Teal,
        _ => WidgetParts.Gray,
    };

    /// <summary>Segoe Fluent Icons for the Mac's symbols: text.alignleft, link, photo, doc, camera.viewfinder.</summary>
    public static string KindGlyph(ClipKind kind) => kind switch
    {
        ClipKind.Link => "",
        ClipKind.Image => "",
        ClipKind.Files => "",
        ClipKind.Screenshot => "",
        _ => "",
    };

    /// <summary>The top band: symbol, kind (on wide cards) and time, the time under the kind when the row asks.</summary>
    private static Grid Band(ClipCardModel model, PanelLook look)
    {
        var kind = model.Item.Content.Kind;
        var showsTitle = ClipCardLayout.ShowsTitle(model.Width);
        var stacked = showsTitle && model.StacksTime;
        var band = new Grid
        {
            Height = stacked ? 34 : 24,
            Padding = new Thickness(8, 0, 8, 0),
            Background = WidgetParts.Brush(KindColor(kind), 0.28),
        };
        // The app it came from, as on the Mac; the kind's symbol when that isn't known.
        FrameworkElement icon = model.AppIcon is { } appIcon
            ? new Image { Source = appIcon, Width = 14, Height = 14, Stretch = Stretch.Uniform }
            : WidgetParts.Icon(KindGlyph(kind), 10, look.Foreground);
        icon.Width = 14;
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var title = new TextBlock
        {
            Text = model.Title,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var time = new TextBlock
        {
            Text = model.Time,
            FontSize = 9,
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Secondary,
            MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (stacked)
        {
            var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            top.Children.Add(icon);
            top.Children.Add(title);
            // Under the kind, past the symbol.
            time.Margin = new Thickness(19, 0, 0, 0);
            var column = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            column.Children.Add(top);
            column.Children.Add(time);
            band.Children.Add(column);
            return band;
        }
        band.ColumnSpacing = 5;
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        icon.VerticalAlignment = VerticalAlignment.Center;
        band.Children.Add(icon);
        if (showsTitle)
        {
            SetColumn(title, 1);
            band.Children.Add(title);
        }
        SetColumn(time, 2);
        band.Children.Add(time);
        return band;
    }

    private static string Describe(ClipCardModel model)
    {
        var content = model.Item.Content;
        var detail = content.Kind switch
        {
            ClipKind.Text or ClipKind.Link => ClipContent.Cut(content.Text ?? "", 120),
            ClipKind.Files or ClipKind.Screenshot => TrayList.DisplayName(content.Paths[0]),
            _ => model.Item.PixelSize is { } s ? $"{s.Width}×{s.Height}" : "",
        };
        return string.Join(", ", new[] { model.Title, detail, model.Time }.Where(t => t.Length > 0));
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this).Properties;
        if (point.IsRightButtonPressed)
        {
            // Handled here, so the notch's own menu doesn't open instead.
            e.Handled = true;
            MenuRequested?.Invoke();
            return;
        }
        if (!point.IsLeftButtonPressed)
        {
            return;
        }
        CapturePointer(e.Pointer);
        Set(pressed: true);
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        var wasPressed = isPressed;
        ReleasePointerCapture(e.Pointer);
        Set(pressed: false);
        var point = e.GetCurrentPoint(this).Position;
        if (wasPressed && point.X >= 0 && point.Y >= 0 && point.X <= ActualWidth && point.Y <= ActualHeight)
        {
            e.Handled = true;
            Click?.Invoke();
        }
    }

    private void Set(bool? hovered = null, bool? pressed = null)
    {
        isHovered = hovered ?? isHovered;
        isPressed = pressed ?? isPressed;
        Update();
    }

    private void Update()
    {
        Background = PanelLook.White(isPressed ? 0.16 : isHovered ? 0.13 : 0.07);
    }
}
