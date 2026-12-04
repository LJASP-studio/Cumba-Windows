using System.Runtime.InteropServices;
using Cumba.Core.Notch;
using Cumba.Interop;
using Cumba.Live;
using Cumba.Media;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Notch;

/// <summary>
/// The notch, drawn against the top edge of the display chosen in Settings > Displays. The window has a fixed size
/// (the largest panel plus its shadow and tab bar) and is transparent outside the shape; it
/// never takes focus, stays off the taskbar and Alt+Tab, and a window region lets clicks
/// outside the shape fall through. The recipe is the one Faz 0 measured.
/// </summary>
internal sealed partial class NotchWindow : Window
{
    private const uint SubclassId = 1;

    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly IntPtr hwnd;
    private readonly Native.SubclassProc subclassProc;
    private readonly FullScreenWatcher fullScreen;
    private readonly PointerDisplayWatcher pointerDisplay = new();
    private readonly NotchDriver driver;
    private readonly TabState tabs;
    private readonly Agents.AgentService? agents;
    private readonly Grid root = new() { Background = PanelLook.Clear };
    /// <summary>Holds focus when no field should: invisible, out of the pointer's and Narrator's way.</summary>
    private readonly ContentControl focusPark = new()
    {
        Width = 1,
        Height = 1,
        Opacity = 0,
        IsTabStop = true,
        IsHitTestVisible = false,
        UseSystemFocusVisuals = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly NotchDecor decor = new();
    private readonly PanelView panel;
    private readonly FloatingTabBar tabBar;
    private readonly ShapeMotion motion;
    private readonly NotchFill fill;
    private readonly NotchEdge edge;
    private readonly Visual contentVisual;
    private readonly Visual sceneryVisual;
    private readonly Visual tabBarVisual;
    private NotchGeometry geometry;
    /// <summary>The monitor the notch is on, and the setting that chose it.</summary>
    private IntPtr screen;
    private PanelScreen screenChoice;
    private double scale = 1;
    private bool isHidden;
    private bool keptOpenForWidget;
    private bool topmostRepairQueued;

    public NotchWindow(AppModel model, LiveActivities live, WidgetServices services, MediaService media, Action<string?> openSettings)
    {
        this.model = model;
        this.live = live;
        tabs = new TabState(model);
        screenChoice = PanelScreens.Parse(model.Settings.GetText(PanelScreens.Key));
        screen = Displays.Choose(screenChoice);
        geometry = Geometry();
        Title = "Cumba";
        driver = new NotchDriver(new UiTimer(DispatcherQueue));

        agents = services.Find<Agents.AgentService>();
        var widgets = new WidgetContext(model, services, media, openSettings, ShowWidgetMenu);
        // As the Mac: a widget keeps the panel open by pinning it, and unpins only what it pinned.
        widgets.Panel.KeepOpen = keep =>
        {
            if (keep && driver.State == NotchState.Expanded)
            {
                keptOpenForWidget = true;
                driver.Send(NotchEvent.PinToggled);
            }
            else if (!keep && keptOpenForWidget)
            {
                keptOpenForWidget = false;
                if (driver.State == NotchState.Pinned)
                {
                    driver.Send(NotchEvent.PinToggled);
                }
            }
        };
        widgets.Panel.Close = () => driver.Send(NotchEvent.Reset);
        widgets.Panel.WantKeyboard = TakeKeyboard;
        widgets.Panel.KeyboardDone = ReturnKeyboard;
        widgets.Panel.HasKeyboard = () => hasKeyboard;
        widgets.Panel.ParkFocus = ParkFocus;
        panel = new PanelView(model, tabs, widgets) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        panel.PinToggled += () => driver.Send(NotchEvent.PinToggled);
        panel.KeyboardWanted += TakeKeyboard;
        panel.KeyboardDone += ReturnKeyboard;
        panel.ModeChanged += mode =>
        {
            if (mode != PanelMode.Editor)
            {
                ReturnKeyboard();
            }
            Resize(animate: true);
        };
        panel.ShowsTabChanged += () => Resize(animate: true);
        panel.HeightsChanged += () => Resize(animate: true);
        tabBar = new FloatingTabBar(tabs);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(focusPark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        root.Children.Add(focusPark);
        root.Children.Add(peekRow);
        root.Children.Add(noticeLayer);
        root.Children.Add(panel);
        hello = new HelloStroke(model.Strings["Hello"]);
        root.Children.Add(hello);
        root.Children.Add(tabBar);
        root.RequestedTheme = ElementTheme.Dark;
        // The content first, then the window recipe (as in Faz 0): set before there is any
        // content, the transparent backdrop leaves the window black outside the shape.
        Content = root;
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        // Subclass first, so the frame change below already goes through WM_NCCALCSIZE.
        subclassProc = WndProc;
        Native.SetWindowSubclass(hwnd, subclassProc, SubclassId, UIntPtr.Zero);
        ConfigureWindow();

        var compositor = ElementCompositionPreview.GetElementVisual(root).Compositor;
        motion = new ShapeMotion(compositor);
        fill = new NotchFill(motion);
        edge = new NotchEdge(motion);
        ElementCompositionPreview.SetElementChildVisual(decor.ShapeHost, fill.Root);
        ElementCompositionPreview.SetElementChildVisual(decor.EdgeHost, edge.Root);
        // The panel follows the shape's left edge while it springs to another tab's width, so
        // its clip, in the panel's own space, moves back by the same amount.
        var panelVisual = ElementCompositionPreview.GetElementVisual(panel);
        panelVisual.Clip = compositor.CreateGeometricClip(motion.Body($"p.PX + {ShapeMotion.FollowX}"));
        ElementCompositionPreview.SetIsTranslationEnabled(panel, true);
        motion.Bind(panelVisual, "Translation", $"Vector3({ShapeMotion.FollowX}, 0, 0)");
        panel.FollowShape(motion);
        contentVisual = ElementCompositionPreview.GetElementVisual(panel.ContentLayer);
        sceneryVisual = ElementCompositionPreview.GetElementVisual(panel.SceneryLayer);
        ElementCompositionPreview.SetIsTranslationEnabled(tabBar, true);
        tabBarVisual = ElementCompositionPreview.GetElementVisual(tabBar);
        SetUpPeek(compositor);

        driver.StateChanged += (_, state) =>
        {
            if (state != NotchState.Pinned)
            {
                // Unpinned by hand or closed: the widget's hold is gone.
                keptOpenForWidget = false;
            }
            ShowState(animate: true);
        };
        fullScreen = new FullScreenWatcher(hwnd);
        fullScreen.Changed += _ => UpdateVisibility();
        pointerDisplay.Current = () => screen;
        pointerDisplay.Moved += () =>
        {
            // As on the Mac, the open panel stays where it is.
            if (!driver.State.IsOpen())
            {
                MoveToScreen();
            }
        };
        swipeEnd = DispatcherQueue.CreateTimer();
        SetUpInput();

        // After the panel's own handler, which slides the pages.
        tabs.Changed += animated => Resize(animated);
        ApplyBehavior();
        ApplyTheme(animate: false);
        Relayout(animate: false);
        ShowState(animate: false);
        model.Changed += OnModelChanged;
        Closed += (_, _) =>
        {
            fullScreen.Dispose();
            pointerDisplay.Dispose();
            decor.Close();
        };
    }

    /// <summary>
    /// A menu at this screen point: Cumba's own (null entries) on a right-click, or a
    /// widget's. The panel stays open while it's up.
    /// </summary>
    public event Action<int, int, IReadOnlyList<MenuEntry>?>? MenuRequested;

    public void Show()
    {
        UpdateVisibility(force: true);
        if (LaunchOptions.Current.Pins)
        {
            driver.Send(NotchEvent.Clicked);
            driver.Send(NotchEvent.PinToggled);
        }
    }

    /// <summary>"Reset Panel": back to closed, placed again, on top again.</summary>
    public void ResetPanel()
    {
        driver.Send(NotchEvent.Reset);
        Place();
        ShowState(animate: false);
        PutOnTop();
        Log.Write($"panel reset");
    }

    /// <summary>The screen, the taskbar or the scale changed, or the session came back.</summary>
    public void OnSystemChanged()
    {
        MoveToScreen();
        PutOnTop();
    }

    /// <summary>Picks the display again (one may have come or gone) and lays the notch out on it.</summary>
    private void MoveToScreen()
    {
        screen = Displays.Choose(screenChoice);
        Relayout(animate: false);
        Place();
    }

    private void ConfigureWindow() => NotchChrome.Configure(this, hwnd, clickThrough: false);

    /// <summary>Centered at the top of its display's work area, at that display's scale.</summary>
    private void Place()
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(screen, ref info))
        {
            // The display went away before WM_DISPLAYCHANGE got here.
            screen = Displays.Choose(screenChoice);
            Native.GetMonitorInfo(screen, ref info);
        }
        Native.GetDpiForMonitor(screen, Native.MDT_EFFECTIVE_DPI, out var dpi, out _);
        scale = dpi / 96.0;
        var placement = geometry.WindowPlacement(Pixels(info.rcMonitor), Pixels(info.rcWork), scale);
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, placement.X, placement.Y, placement.Width, placement.Height,
            Native.SWP_NOACTIVATE);
        decor.Follow(hwnd, placement);
        UpdateRegion();
        Log.Write($"placed dpi={dpi} window={placement}");
    }

    private static PixelRect Pixels(Native.RECT r) => new(r.Left, r.Top, r.Width, r.Height);

    /// <summary>Only the region gets the mouse; everything else falls through to the window below.</summary>
    private void UpdateRegion()
    {
        var dips = geometry.RegionRect(ShownState, motion.IsMoving);
        if (greeting || motion.IsMoving)
        {
            // The word and the greeting's shadow, also while the shape goes back.
            var g = geometry.GreetingRegion;
            var left = Math.Min(dips.Left, g.Left);
            var right = Math.Max(dips.Right, g.Right);
            dips = new DipRect(left, 0, right - left, Math.Max(dips.Bottom, g.Bottom));
        }
        var rect = dips.ToPixels(scale);
        var region = Native.CreateRectRgn(rect.X, rect.Y, rect.Right, rect.Bottom);
        // On success the system owns the region.
        if (Native.SetWindowRgn(hwnd, region, true) == 0)
        {
            Native.DeleteObject(region);
        }
    }

    private void UpdateVisibility(bool force = false)
    {
        var settings = model.Settings;
        if (settings.HidesInFullScreen && !settings.IsPaused)
        {
            fullScreen.Start();
        }
        else
        {
            fullScreen.Stop();
        }
        var hide = settings.IsPaused || (settings.HidesInFullScreen && fullScreen.IsFullScreen);
        if (hide == isHidden && !force)
        {
            return;
        }
        isHidden = hide;
        if (hide)
        {
            pointerInside = false;
            driver.Send(NotchEvent.Reset);
            ShowState(animate: false);
            Native.ShowWindow(hwnd, Native.SW_HIDE);
            decor.SetShown(false);
        }
        else
        {
            Place();
            decor.SetShown(true);
            Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            PutOnTop();
        }
        Log.Write($"notch {(hide ? "hidden" : "shown")} paused={settings.IsPaused} fullScreen={fullScreen.IsFullScreen}");
    }

    private void PutOnTop()
    {
        const uint keep = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, keep);
        // The look goes right under the interactive window.
        Native.SetWindowPos(decor.Handle, hwnd, 0, 0, 0, 0, keep);
    }

    /// <summary>
    /// Something can drop the window out of the topmost band (seen right after the first
    /// show); put it back once, without activating it.
    /// </summary>
    private void CheckTopmost()
    {
        var ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        if ((ex & Native.WS_EX_TOPMOST) != 0 || isHidden || topmostRepairQueued)
        {
            return;
        }
        topmostRepairQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            topmostRepairQueued = false;
            PutOnTop();
            Log.Write($"topmost restored");
        });
    }

    private IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        switch (message)
        {
            case Native.WM_MOUSEACTIVATE:
            case Native.WM_NCCALCSIZE:
            case Native.WM_NCHITTEST:
            case Native.WM_NCACTIVATE:
                if (NotchChrome.Handle(message, wParam) is { } handled)
                {
                    return handled;
                }
                break;
            case Native.WM_ACTIVATE:
                OnActivate((wParam.ToInt64() & 0xFFFF) != Native.WA_INACTIVE, lParam);
                break;
            case FullScreenWatcher.AppBarCallback:
                fullScreen?.OnAppBarMessage(wParam, lParam);
                return IntPtr.Zero;
            case Native.WM_DPICHANGED:
            {
                var result = Native.DefSubclassProc(window, message, wParam, lParam);
                DispatcherQueue.TryEnqueue(MoveToScreen);
                return result;
            }
            case Native.WM_WINDOWPOSCHANGED:
            {
                var result = Native.DefSubclassProc(window, message, wParam, lParam);
                CheckTopmost();
                return result;
            }
            case Native.WM_DISPLAYCHANGE:
                DispatcherQueue.TryEnqueue(MoveToScreen);
                break;
        }
        return Native.DefSubclassProc(window, message, wParam, lParam);
    }
}
