using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Cumba.NotchPanel;

/// <summary>
/// The panel's small round button, as the Mac's PanelButtonStyle: no background at rest, a
/// faint one on hover, stronger when selected or pressed, and a slight shrink while pressed.
/// The notch never takes focus, so it reacts to the pointer only; Narrator presses it
/// through its automation peer.
/// </summary>
internal sealed partial class PanelButton : Grid, IPanelActions
{
    private readonly Border back = new();
    private bool isHovered;
    private bool isPressed;
    private bool isSelected;
    private bool isActive = true;

    public PanelButton(UIElement content, double size = 26)
    {
        MinWidth = size;
        MinHeight = size * 0.85;
        Background = PanelLook.Clear;
        back.BackgroundTransition = new BrushTransition { Duration = TimeSpan.FromMilliseconds(150) };
        back.Background = PanelLook.Clear;
        Children.Add(back);
        if (content is FrameworkElement element)
        {
            element.HorizontalAlignment = HorizontalAlignment.Center;
            element.VerticalAlignment = VerticalAlignment.Center;
        }
        Children.Add(content);
        ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(150) };
        SizeChanged += (_, e) =>
        {
            back.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
            CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        };
        PointerEntered += (_, _) => Set(hovered: true);
        PointerExited += (_, _) => Set(hovered: false, pressed: false);
        PointerCanceled += (_, _) => Set(pressed: false);
        PointerCaptureLost += (_, _) => Set(pressed: false);
        PointerPressed += OnPressed;
        PointerReleased += OnReleased;
    }

    public event Action? Click;

    /// <summary>Right-clicked (or its menu asked for through UI Automation); the notch's own menu doesn't open then.</summary>
    public event Action? MenuRequested;

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            isSelected = value;
            Update();
        }
    }

    /// <summary>False where the content draws the selection itself; Narrator still hears it.</summary>
    public bool ShowsSelection { get; set; } = true;

    /// <summary>A button that can't act now is faded and ignores the pointer, like the Mac's.</summary>
    public bool IsActive
    {
        set
        {
            isActive = value;
            Opacity = value ? 1 : 0.4;
            IsHitTestVisible = value;
        }
    }

    public string Label
    {
        set
        {
            AutomationProperties.SetName(this, value);
            ToolTipService.SetToolTip(this, value);
        }
    }

    Action? IPanelActions.Invoke => () => Click?.Invoke();

    Action? IPanelActions.OpenMenu => MenuRequested is null ? null : () => MenuRequested?.Invoke();

    /// <summary>What it is to Narrator: a tab, a choice or a toggle shows <see cref="IsSelected"/> as its state.</summary>
    public PanelRole Role { get; set; }

    bool IPanelActions.IsOn => isSelected;

    bool IPanelActions.CanAct => isActive && Visibility == Visibility.Visible;

    protected override AutomationPeer OnCreateAutomationPeer() => new PanelPeer(this, this);

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && MenuRequested is not null && isActive)
        {
            e.Handled = true;
            MenuRequested();
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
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
        var opacity = isPressed ? 0.24 : isSelected && ShowsSelection ? 0.18 : isHovered ? 0.12 : 0;
        back.Background = opacity > 0 ? PanelLook.White(opacity) : PanelLook.Clear;
        Scale = isPressed ? new Vector3(0.9f, 0.9f, 1) : Vector3.One;
    }
}
