using Cumba.Interop;
using Cumba.NotchPanel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Notch;

/// <summary>
/// Sets up a notch window the way Faz 0 measured: a borderless popup, transparent outside
/// what it draws, on top, never activated, off the taskbar and Alt+Tab.
/// </summary>
internal static class NotchChrome
{
    public static void Configure(Window window, IntPtr hwnd, bool clickThrough)
    {
        if (window.AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            presenter = OverlappedPresenter.Create();
            window.AppWindow.SetPresenter(presenter);
        }
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        window.AppWindow.IsShownInSwitchers = false;

        var ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex = (ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST) & ~Native.WS_EX_APPWINDOW;
        if (clickThrough)
        {
            // Every click goes to the window below, wherever it lands.
            ex |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT;
        }
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        if (clickThrough)
        {
            Native.SetLayeredWindowAttributes(hwnd, 0, 255, Native.LWA_ALPHA);
        }

        // A plain popup: no caption or frame, the client area is the whole window, and DWM
        // treats all of it as glass, so transparent pixels show the desktop.
        var style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE).ToInt64();
        style = (style & ~Native.WS_FRAME_BITS) | Native.WS_POPUP;
        Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, new IntPtr(style));
        var margins = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        Native.DwmExtendFrameIntoClientArea(hwnd, ref margins);
        var corner = Native.DWMWCP_DONOTROUND;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        var border = Native.DWMWA_COLOR_NONE;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_BORDER_COLOR, ref border, sizeof(uint));
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        window.SystemBackdrop = new TransparentBackdrop();
    }

    /// <summary>The window procedure part both notch windows share; null lets the default run.</summary>
    public static IntPtr? Handle(uint message, IntPtr wParam) => message switch
    {
        Native.WM_MOUSEACTIVATE => new IntPtr(Native.MA_NOACTIVATE),
        // No non-client area at all: the client rect is the window rect.
        Native.WM_NCCALCSIZE when wParam != IntPtr.Zero => IntPtr.Zero,
        // WinUI treats the top 32 pixels as a title bar: a press there would start a window
        // drag and paint a caption over the panel. All of the notch is content.
        Native.WM_NCHITTEST => new IntPtr(Native.HTCLIENT),
        // Nothing to paint for (in)activation; the default would draw a caption.
        Native.WM_NCACTIVATE => new IntPtr(1),
        _ => null,
    };
}

/// <summary>
/// The notch's look, under the interactive window: its fill and shadow and its edge. It
/// lets every click through, so the shadow and the neon glow can reach past the shape while
/// the window above takes clicks on the shape only.
/// </summary>
internal sealed class NotchDecor : Window
{
    private const uint SubclassId = 2;
    private readonly Native.SubclassProc subclassProc;

    public NotchDecor()
    {
        // Only drawing, so screen readers see one Cumba window, the notch itself.
        Title = "";
        var root = new Grid { Background = PanelLook.Clear, IsHitTestVisible = false, RequestedTheme = ElementTheme.Dark };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(root, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        ShapeHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        EdgeHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        root.Children.Add(ShapeHost);
        root.Children.Add(EdgeHost);
        Content = root;
        Handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        subclassProc = (window, message, wParam, lParam, _, _) =>
            NotchChrome.Handle(message, wParam) ?? Native.DefSubclassProc(window, message, wParam, lParam);
        Native.SetWindowSubclass(Handle, subclassProc, SubclassId, UIntPtr.Zero);
        NotchChrome.Configure(this, Handle, clickThrough: true);
    }

    public IntPtr Handle { get; }

    public Grid ShapeHost { get; }

    public Grid EdgeHost { get; }

    /// <summary>Same place and size as the notch window, right under it.</summary>
    public void Follow(IntPtr notch, Core.Notch.PixelRect placement)
    {
        Native.SetWindowPos(Handle, notch, placement.X, placement.Y, placement.Width, placement.Height, Native.SWP_NOACTIVATE);
    }

    public void SetShown(bool shown) => Native.ShowWindow(Handle, shown ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);
}
