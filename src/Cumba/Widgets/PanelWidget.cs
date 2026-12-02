using Cumba.Media;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>What widgets may use: settings and strings, the services behind them, Settings, and a menu at the pointer.</summary>
internal sealed record WidgetContext(
    AppModel Model, WidgetServices Services, MediaService Media, Action<string?> OpenSettings, Action<IReadOnlyList<MenuEntry>> ShowMenu)
{
    public Cumba.Core.Localization.Localizer Strings => Model.Strings;

    /// <summary>What a widget may ask of the panel itself; the notch fills it in.</summary>
    public PanelControl Panel { get; } = new();
}

/// <summary>What a widget may ask of the panel, as the Mac's PanelControl.</summary>
internal sealed class PanelControl
{
    /// <summary>Keeps the panel open while true, e.g. while the teleprompter runs; false lets it close again.</summary>
    public Action<bool> KeepOpen { get; set; } = _ => { };

    /// <summary>Closes the panel, e.g. on Escape in a text field.</summary>
    public Action Close { get; set; } = () => { };

    /// <summary>A widget's text field was clicked: the notch takes the keyboard, as for a tab's name.</summary>
    public Action WantKeyboard { get; set; } = () => { };

    /// <summary>Enter, Esc or Save in that field: the keyboard goes back to the app that had it.</summary>
    public Action KeyboardDone { get; set; } = () => { };

    /// <summary>The notch has the keyboard now (a field in it is being typed in).</summary>
    public Func<bool> HasKeyboard { get; set; } = () => false;

    /// <summary>Takes focus out of the panel's fields, so none shows a caret it can't use.</summary>
    public Action ParkFocus { get; set; } = () => { };
}

/// <summary>
/// One widget in the panel. It lives as long as it's in a tab and moves between pages when
/// the panel is laid out again.
/// </summary>
internal abstract class PanelWidget : Grid
{
    /// <summary>The Mac's WidgetCard padding.</summary>
    protected const double Padding10 = 10;

    protected PanelWidget()
    {
        Padding = new Thickness(Padding10);
    }

    /// <summary>Alone in its tab, the widget has room for its detailed view.</summary>
    public bool IsDetailed { get; private set; }

    /// <summary>Whether the panel is open; clocks and progress run only then.</summary>
    public bool IsOnScreen { get; private set; }

    protected PanelLook? Look { get; private set; }

    public void Apply(PanelLook look, bool detailed)
    {
        Look = look;
        IsDetailed = detailed;
        Render();
    }

    public void SetOnScreen(bool onScreen)
    {
        if (onScreen == IsOnScreen)
        {
            return;
        }
        IsOnScreen = onScreen;
        OnScreenChanged();
    }

    /// <summary>Builds or updates the view for <see cref="Look"/> and <see cref="IsDetailed"/>.</summary>
    protected abstract void Render();

    /// <summary>
    /// The height this widget needs at a width, padding included, when the panel's own height
    /// may be too short (the Mac's preferredContentHeight); null takes the panel's.
    /// </summary>
    public virtual double? PreferredContentHeight(double width) => null;

    /// <summary>Raised when <see cref="PreferredContentHeight"/> may give another answer.</summary>
    public event Action? PreferredHeightChanged;

    /// <summary>
    /// Tells the panel once the current work is done, never while it builds its pages: a
    /// widget may change while it's put on screen, inside a tab switch or a relayout.
    /// </summary>
    protected void PreferredHeightMayHaveChanged()
    {
        if (heightChangeQueued)
        {
            return;
        }
        heightChangeQueued = DispatcherQueue.TryEnqueue(() =>
        {
            heightChangeQueued = false;
            PreferredHeightChanged?.Invoke();
        });
    }

    private bool heightChangeQueued;

    /// <summary>
    /// With the Cards style, a color that glows from the card's top left (the Mac's
    /// WidgetCard tint): the album art's for Media, green on a Pomodoro break.
    /// </summary>
    public virtual Windows.UI.Color? CardTint => null;

    /// <summary>Raised when <see cref="CardTint"/> may give another answer.</summary>
    public event Action? CardTintChanged;

    protected void CardTintMayHaveChanged() => CardTintChanged?.Invoke();

    /// <summary>The widget's natural height at a width: what its content takes, unlimited.</summary>
    protected double NaturalHeight(double width)
    {
        Measure(new Windows.Foundation.Size(Math.Max(1, width), double.PositiveInfinity));
        return DesiredSize.Height;
    }

    protected virtual void OnScreenChanged()
    {
    }

    /// <summary>The widget left the panel for good.</summary>
    public virtual void Close()
    {
    }

    protected TextBlock Text(double points, Microsoft.UI.Xaml.Media.Brush? brush = null, bool semibold = false)
    {
        var look = Look!;
        return new TextBlock
        {
            FontSize = look.Size(points),
            FontFamily = look.Font ?? Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily,
            Foreground = brush ?? look.Foreground,
            FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxLines = 1,
        };
    }
}
