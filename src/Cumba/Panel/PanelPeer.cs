using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace Cumba.NotchPanel;

/// <summary>What a panel button is to UI Automation besides a plain button.</summary>
internal enum PanelRole
{
    Plain,
    /// <summary>One of the tabs; selected or not.</summary>
    Tab,
    /// <summary>One choice of a set, like a radio button.</summary>
    Choice,
    /// <summary>On or off, like a toggle button.</summary>
    Toggle,
}

/// <summary>What a pointer-only panel element offers to UI Automation.</summary>
internal interface IPanelActions
{
    /// <summary>Runs what a click runs; null when a click does nothing.</summary>
    Action? Invoke { get; }

    /// <summary>Opens the element's menu; null without one.</summary>
    Action? OpenMenu { get; }

    PanelRole Role { get; }

    /// <summary>Selected (a tab or choice) or on (a toggle).</summary>
    bool IsOn { get; }

    bool CanAct { get; }
}

/// <summary>
/// Makes a panel element that reacts to the pointer only a button for Narrator and other
/// assistive tools, as the Mac's buttons are for VoiceOver: Invoke runs its click, a tab
/// or a choice says whether it's selected, a toggle whether it's on, and a menu opens
/// through UI Automation's ShowContextMenu (the notch never takes the keyboard, so
/// Shift+F10 can't reach it).
/// </summary>
internal sealed partial class PanelPeer(FrameworkElement owner, IPanelActions actions)
    : FrameworkElementAutomationPeer(owner), IInvokeProvider, ISelectionItemProvider, IToggleProvider
{
    private bool Selects => actions.Role is PanelRole.Tab or PanelRole.Choice;

    public bool IsSelected => Selects && actions.IsOn;

    public IRawElementProviderSimple? SelectionContainer => null;

    public Microsoft.UI.Xaml.Automation.ToggleState ToggleState =>
        actions.IsOn ? Microsoft.UI.Xaml.Automation.ToggleState.On : Microsoft.UI.Xaml.Automation.ToggleState.Off;

    public void Toggle() => Invoke();

    public void Invoke()
    {
        if (actions.CanAct)
        {
            actions.Invoke?.Invoke();
        }
    }

    public void Select()
    {
        if (!actions.IsOn)
        {
            Invoke();
        }
    }

    public void AddToSelection() => Select();

    public void RemoveFromSelection()
    {
    }

    protected override object? GetPatternCore(PatternInterface patternInterface) => patternInterface switch
    {
        PatternInterface.Invoke when actions.Invoke is not null && actions.Role != PanelRole.Toggle => this,
        PatternInterface.SelectionItem when Selects => this,
        PatternInterface.Toggle when actions.Role == PanelRole.Toggle => this,
        _ => base.GetPatternCore(patternInterface),
    };

    protected override AutomationControlType GetAutomationControlTypeCore() => actions.Role switch
    {
        PanelRole.Tab => AutomationControlType.TabItem,
        PanelRole.Choice => AutomationControlType.RadioButton,
        _ when actions.Invoke is not null => AutomationControlType.Button,
        _ => AutomationControlType.ListItem,
    };

    protected override string GetClassNameCore() => Owner.GetType().Name;

    protected override bool IsEnabledCore() => actions.CanAct;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => true;

    protected override void ShowContextMenuCore()
    {
        if (actions.CanAct)
        {
            actions.OpenMenu?.Invoke();
        }
    }
}

/// <summary>
/// A pointer-only area of the panel that acts as a button: a left click pressed and released
/// on it runs <see cref="Click"/>, a right-click raises <see cref="MenuRequested"/>, and both
/// are there for UI Automation too.
/// </summary>
internal sealed partial class ClickArea : Microsoft.UI.Xaml.Controls.Grid, IPanelActions
{
    private bool pressed;

    public ClickArea(UIElement? content = null)
    {
        Background = PanelLook.Clear;
        if (content is not null)
        {
            Children.Add(content);
        }
        PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(this).Properties;
            if (point.IsRightButtonPressed && MenuRequested is not null)
            {
                // Handled here, so the notch's own menu doesn't open instead.
                e.Handled = true;
                MenuRequested();
                return;
            }
            if (!point.IsLeftButtonPressed || Click is null)
            {
                return;
            }
            pressed = CapturePointer(e.Pointer);
            e.Handled = true;
        };
        PointerReleased += (_, e) =>
        {
            if (!pressed)
            {
                return;
            }
            pressed = false;
            ReleasePointerCapture(e.Pointer);
            var point = e.GetCurrentPoint(this).Position;
            if (point.X >= 0 && point.Y >= 0 && point.X <= ActualWidth && point.Y <= ActualHeight)
            {
                e.Handled = true;
                Click?.Invoke();
            }
        };
        PointerCaptureLost += (_, _) => pressed = false;
    }

    public event Action? Click;

    public event Action? MenuRequested;

    Action? IPanelActions.Invoke => Click is null ? null : () => Click?.Invoke();

    Action? IPanelActions.OpenMenu => MenuRequested is null ? null : () => MenuRequested?.Invoke();

    /// <summary>What it is to Narrator; a tab or choice shows <see cref="IsOn"/> as selected.</summary>
    public PanelRole Role { get; set; }

    public bool IsOn { get; set; }

    bool IPanelActions.CanAct => IsHitTestVisible && Visibility == Visibility.Visible;

    protected override AutomationPeer OnCreateAutomationPeer() => new PanelPeer(this, this);
}
