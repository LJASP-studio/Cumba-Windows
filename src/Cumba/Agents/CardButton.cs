using System.Numerics;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace Cumba.Agents;

/// <summary>
/// Something in the agent views that acts on a click: a press and a release inside it. Like the
/// panel's other buttons it reacts to the pointer only, since the notch never takes focus.
/// </summary>
internal abstract partial class Pressable : Grid, IPanelActions
{
    private bool isEnabled = true;

    protected Pressable()
    {
        Background = PanelLook.Clear;
        PointerEntered += (_, _) => Set(hovered: true);
        PointerExited += (_, _) => Set(hovered: false, pressed: false);
        PointerCanceled += (_, _) => Set(pressed: false);
        PointerCaptureLost += (_, _) => Set(pressed: false);
        PointerPressed += OnPressed;
        PointerReleased += OnReleased;
    }

    public event Action? Click;

    protected bool IsHovered { get; private set; }
    protected bool IsPressed { get; private set; }

    /// <summary>Something that can't act now is faded and ignores the pointer.</summary>
    public bool IsActive
    {
        get => isEnabled;
        set
        {
            isEnabled = value;
            Opacity = value ? 1 : 0.4;
            IsHitTestVisible = value;
            if (!value)
            {
                Set(hovered: false, pressed: false);
            }
        }
    }

    /// <summary>Shows the hand pointer over it, for things that don't look like buttons.</summary>
    protected void UseHandCursor(bool hand) =>
        ProtectedCursor = hand ? InputSystemCursor.Create(InputSystemCursorShape.Hand) : null;

    /// <summary>Hover or press changed; draw it.</summary>
    protected abstract void ShowState();

    /// <summary>What it is to Narrator; a choice says whether it's picked through <see cref="IsOn"/>.</summary>
    protected virtual PanelRole Role => PanelRole.Plain;

    protected virtual bool IsOn => false;

    Action? IPanelActions.Invoke => () => Click?.Invoke();

    Action? IPanelActions.OpenMenu => null;

    PanelRole IPanelActions.Role => Role;

    bool IPanelActions.IsOn => IsOn;

    bool IPanelActions.CanAct => isEnabled && Visibility == Visibility.Visible;

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new PanelPeer(this, this);

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!isEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        CapturePointer(e.Pointer);
        Set(pressed: true);
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        var wasPressed = IsPressed;
        ReleasePointerCapture(e.Pointer);
        Set(pressed: false);
        var point = e.GetCurrentPoint(this).Position;
        if (isEnabled && wasPressed && point.X >= 0 && point.Y >= 0 && point.X <= ActualWidth && point.Y <= ActualHeight)
        {
            e.Handled = true;
            Click?.Invoke();
        }
    }

    private void Set(bool? hovered = null, bool? pressed = null)
    {
        IsHovered = hovered ?? IsHovered;
        IsPressed = pressed ?? IsPressed;
        ShowState();
    }
}

/// <summary>
/// A small text button for the request cards, like the Mac's small bordered buttons: a faint
/// fill, or a solid one in a color for the main answer (Allow, Approve, Send).
/// </summary>
internal sealed partial class CardButton : Pressable
{
    private readonly Border highlight = new() { CornerRadius = new CornerRadius(5), Background = PanelLook.Clear };

    /// <param name="tint">A solid fill in this color; null for the faint one.</param>
    public CardButton(string text, PanelLook look, HexColor? tint = null)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = look.Size(11),
            FontFamily = look.Font ?? Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily,
            FontWeight = tint is null ? FontWeights.Normal : FontWeights.SemiBold,
            Foreground = tint is { } color ? AgentUi.InkOn(color) : look.Foreground,
            Margin = new Thickness(9, 3, 9, 4),
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(5),
            Background = tint is { } solid ? AgentUi.Brush(solid) : PanelLook.White(0.14),
        });
        Children.Add(highlight);
        Children.Add(label);
        AutomationProperties.SetName(this, text);
        ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(120) };
        SizeChanged += (_, e) => CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
    }

    public string Tip
    {
        set => ToolTipService.SetToolTip(this, value);
    }

    protected override void ShowState()
    {
        var opacity = IsPressed ? 0.22 : IsHovered ? 0.12 : 0;
        highlight.Background = opacity > 0 ? PanelLook.White(opacity) : PanelLook.Clear;
        Scale = IsPressed ? new Vector3(0.96f, 0.96f, 1) : Vector3.One;
    }
}

/// <summary>
/// Lays its children out left to right and moves the ones that don't fit to the next row, so
/// in a narrow widget In Terminal goes under Allow and Deny instead of being cut off.
/// </summary>
internal sealed class WrapRow : Panel
{
    public double Spacing { get; set; } = 6;
    public double RowSpacing { get; set; } = 4;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (width, height) = (0.0, 0.0);
        var (x, rowHeight) = (0.0, 0.0);
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            var size = child.DesiredSize;
            if (size.Width <= 0)
            {
                continue;
            }
            if (x > 0 && x + Spacing + size.Width > availableSize.Width)
            {
                height += rowHeight + RowSpacing;
                x = 0;
                rowHeight = 0;
            }
            x += (x > 0 ? Spacing : 0) + size.Width;
            rowHeight = Math.Max(rowHeight, size.Height);
            width = Math.Max(width, x);
        }
        return new Size(width, height + rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (x, y, rowHeight) = (0.0, 0.0, 0.0);
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (size.Width <= 0)
            {
                child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }
            if (x > 0 && x + Spacing + size.Width > finalSize.Width)
            {
                y += rowHeight + RowSpacing;
                x = 0;
                rowHeight = 0;
            }
            var left = x > 0 ? x + Spacing : 0;
            child.Arrange(new Rect(left, y, Math.Min(size.Width, finalSize.Width), size.Height));
            x = left + size.Width;
            rowHeight = Math.Max(rowHeight, size.Height);
        }
        return finalSize;
    }
}
