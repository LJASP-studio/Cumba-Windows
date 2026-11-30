using Cumba.Interop;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Shell;

/// <summary>One item of Cumba's menu; a null text is a separator.</summary>
internal sealed record MenuEntry(string? Text, Action? Run = null, bool? IsChecked = null)
{
    public static MenuEntry Separator { get; } = new((string?)null);
}

/// <summary>
/// Shows Cumba's menu (the tray icon's and the notch's) as a WinUI menu, so it looks like
/// Windows 11's own menus and follows light and dark mode. The menu needs a window that is in
/// front; this one is a single transparent pixel under the pointer, shown only while the
/// menu is open. When the menu closes, the app that was in front gets the keyboard back.
/// </summary>
internal sealed class MenuHost
{
    private const uint SubclassId = 3;

    private readonly Window window = new();
    private readonly Grid root = new() { Background = PanelLook.Clear };
    private readonly IntPtr hwnd;
    private readonly Native.SubclassProc subclassProc;
    private MenuFlyout? open;
    private Action? pending;
    private IntPtr previous;
    private bool keepsFocus;

    public MenuHost()
    {
        window.Title = "Cumba";
        window.Content = root;
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        subclassProc = (w, message, wParam, lParam, _, _) =>
            message == Native.WM_MOUSEACTIVATE
                ? Native.DefSubclassProc(w, message, wParam, lParam)
                : NotchChrome.Handle(message, wParam) ?? Native.DefSubclassProc(w, message, wParam, lParam);
        Native.SetWindowSubclass(hwnd, subclassProc, SubclassId, UIntPtr.Zero);
        NotchChrome.Configure(window, hwnd, clickThrough: false);
        // Unlike the notch, this window takes focus: the menu needs the keyboard and closes
        // when something else is clicked.
        var ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() & ~Native.WS_EX_NOACTIVATE;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    /// <summary>Raised when the menu has closed, after any item ran.</summary>
    public event Action? Closed;

    public bool IsOpen => open is not null;

    /// <summary>Opens the menu with its top left corner at a screen point (in pixels).</summary>
    public void Show(int x, int y, IReadOnlyList<MenuEntry> entries)
    {
        open?.Hide();
        // In its own window the menu's see-through in-app fill would show the desktop raw, so
        // it gets the solid fill Windows 11 menus use when transparency effects are off.
        var dark = IsDarkMode();
        root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        var presenter = new Style(typeof(MenuFlyoutPresenter));
        presenter.Setters.Add(new Setter(Control.BackgroundProperty,
            new SolidColorBrush(dark ? Windows.UI.Color.FromArgb(255, 0x2C, 0x2C, 0x2C) : Windows.UI.Color.FromArgb(255, 0xF9, 0xF9, 0xF9))));
        var flyout = new MenuFlyout { ShouldConstrainToRootBounds = false, MenuFlyoutPresenterStyle = presenter };
        foreach (var entry in entries)
        {
            flyout.Items.Add(Item(entry));
        }
        flyout.Closed += (_, _) => OnClosed(flyout);
        open = flyout;
        keepsFocus = false;
        previous = Native.GetForegroundWindow();

        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 1, 1, Native.SWP_SHOWWINDOW);
        window.Activate();
        Native.SetForegroundWindow(hwnd);
        if (root.XamlRoot is null)
        {
            root.Loaded += ShowWhenLoaded;
        }
        else
        {
            ShowNow();
        }

        void ShowWhenLoaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= ShowWhenLoaded;
            ShowNow();
        }

        void ShowNow()
        {
            if (open == flyout)
            {
                flyout.ShowAt(root, new FlyoutShowOptions { Position = new Windows.Foundation.Point(0, 0), ShowMode = FlyoutShowMode.Standard });
            }
        }
    }

    /// <summary>Windows' app mode ("Choose your default app mode"): dark when its background is dark.</summary>
    private static bool IsDarkMode()
    {
        var background = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        return background.R + background.G + background.B < 382;
    }

    /// <summary>An item that opens a window keeps the keyboard there instead of giving it back.</summary>
    public void KeepFocusAfterClose() => keepsFocus = true;

    private MenuFlyoutItemBase Item(MenuEntry entry)
    {
        if (entry.Text is null)
        {
            return new MenuFlyoutSeparator();
        }
        MenuFlyoutItem item = entry.IsChecked is { } isChecked
            ? new ToggleMenuFlyoutItem { Text = entry.Text, IsChecked = isChecked }
            : new MenuFlyoutItem { Text = entry.Text };
        // Run after the menu has closed, so a window it opens isn't fighting the menu for focus.
        item.Click += (_, _) => pending = entry.Run;
        return item;
    }

    private void OnClosed(MenuFlyout flyout)
    {
        if (open != flyout)
        {
            return;
        }
        open = null;
        var run = pending;
        pending = null;
        window.AppWindow.Hide();
        run?.Invoke();
        if (!keepsFocus && previous != IntPtr.Zero && previous != hwnd)
        {
            Native.SetForegroundWindow(previous);
        }
        Closed?.Invoke();
    }

    public void Close() => window.Close();
}
