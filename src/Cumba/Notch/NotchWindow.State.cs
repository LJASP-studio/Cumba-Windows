using System.Numerics;
using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.Interop;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace Cumba.Notch;

/// <summary>The notch's states and how it moves between them, and the pointer.</summary>
internal sealed partial class NotchWindow
{
    /// <summary>Panel size and tab changes move the shape like the Mac's .smooth(duration: 0.3).</summary>
    private static readonly ThemeSpring ResizeSpring = new(0.3, 1);

    private readonly TabSwipeTracker swipe = new();
    private readonly DispatcherQueueTimer swipeEnd;
    private NotchState shown = NotchState.Closed;
    private bool pointerInside;
    /// <summary>While Cumba's menu is open from the notch, the panel stays as it is.</summary>
    private bool menuOpen;

    /// <summary>The state drawn: the driver's, unless the Appearance page previews one.</summary>
    private NotchState ShownState => model.Preview switch
    {
        PanelPreview.Open => NotchState.Pinned,
        PanelPreview.Closed => NotchState.Closed,
        PanelPreview.Peek => NotchState.Peek,
        _ => driver.State,
    };

    private void OnModelChanged(ModelChange what)
    {
        if (what.HasFlag(ModelChange.Behavior))
        {
            ApplyBehavior();
        }
        if ((what & (ModelChange.Theme | ModelChange.Look)) != 0)
        {
            ApplyTheme(animate: true);
        }
        if ((what & (ModelChange.Theme | ModelChange.Look | ModelChange.PanelSize | ModelChange.Tabs)) != 0)
        {
            Relayout(animate: true);
        }
        if ((what & (ModelChange.Paused | ModelChange.Behavior)) != 0)
        {
            UpdateVisibility();
        }
        if (what.HasFlag(ModelChange.Preview))
        {
            driver.RestsClosed = model.Preview == PanelPreview.Closed;
            RefreshPeek();
            ShowState(animate: true);
        }
    }

    private void ApplyBehavior()
    {
        var settings = model.Settings;
        driver.OpensOnHover = settings.OpensOnHover;
        driver.OpenDelay = TimeSpan.FromSeconds(settings.OpenDelay);
        driver.CloseDelay = TimeSpan.FromSeconds(settings.CloseDelay);
        var choice = PanelScreens.Parse(settings.GetText(PanelScreens.Key));
        if (choice == PanelScreen.Pointer)
        {
            pointerDisplay.Start();
        }
        else
        {
            pointerDisplay.Stop();
        }
        if (choice != screenChoice)
        {
            screenChoice = choice;
            MoveToScreen();
        }
    }

    private void ApplyTheme(bool animate)
    {
        var theme = model.Theme;
        var (top, bottom) = ThemeLook.Fill(theme, reduceTransparency: !model.Look.TransparencyEnabled);
        fill.SetColors(top, bottom, animate);
        edge.SetTheme(theme, model.Look.HighContrast);
        fill.SetShadow(theme.Shadow && (shown.IsOpen() || greeting), animate);
        ApplyPeekStyle();
    }

    /// <summary>New panel size, tab style or tabs: size the window, lay the panel out, move the shape.</summary>
    private void Relayout(bool animate)
    {
        var previousTab = tabs.SelectedId;
        var next = Geometry();
        var canvasChanged = next.CanvasSize != geometry.CanvasSize;
        geometry = next;
        var canvas = geometry.CanvasSize;
        var open = geometry.ShapeRect(NotchState.Expanded);
        motion.SetCanvas((float)canvas.Width, (float)canvas.Height, (float)open.X, (float)open.Height);
        decor.ShapeHost.Width = decor.EdgeHost.Width = canvas.Width;
        decor.ShapeHost.Height = decor.EdgeHost.Height = canvas.Height;
        panel.Margin = new Thickness(open.X, 0, 0, 0);
        var look = new PanelLook(model.Theme, geometry.Size, reduceTransparency: !model.Look.TransparencyEnabled);
        panel.Refresh(look, geometry, PageWidths());
        tabBar.Refresh(look, geometry.TabBarStyle);
        tabBar.Margin = new Thickness(0, geometry.FloatingTabBarArea.Y, 0, 0);
        tabs.Sync(previousTab);
        LayoutPeek();
        PlaceHello();
        if (canvasChanged)
        {
            Place();
        }
        MoveShape(ResizeSpring, jump: !animate);
        UpdateTabBar(animate: false);
    }

    /// <summary>Moves to the state to draw: springs the shape and brings the content in or out.</summary>
    private void ShowState(bool animate)
    {
        var target = ShownState;
        var wasOpen = shown.IsOpen();
        shown = target;
        panel.SetPinned(target == NotchState.Pinned);
        if (target.IsOpen() == wasOpen && animate)
        {
            MoveShape(ThemeLook.SpringFor(model.Theme, target.IsOpen()), jump: false);
            UpdatePeek(animate);
            return;
        }
        // Opening and closing keep the content where it is laid out; it fades and scales instead.
        motion.FollowResize(false);
        if (target.IsOpen() && !wasOpen)
        {
            // Opening the panel ends the greeting, as on the Mac.
            if (greeting)
            {
                greeting = false;
                hello?.Hide();
            }
            PanelOpened?.Invoke();
            // The opening spring below takes the shape to this tab's width.
            opening = true;
            var agentWorks = agents?.Sessions.Any(s => s.IsActive) == true;
            tabs.Select(model.Settings.TabToOpen(tabs.Tabs, agentWorks), animated: false);
            opening = false;
        }
        MoveShape(ThemeLook.SpringFor(model.Theme, target.IsOpen()), jump: !animate);
        ShowContent(target.IsOpen(), animate);
        UpdatePeek(animate);
        Log.Write($"state {target}");
    }

    /// <param name="slide">Along the tab pages' slide instead of the spring (another tab's size).</param>
    private void MoveShape(ThemeSpring spring, bool jump, bool slide = false)
    {
        var greets = ShowsGreeting;
        var size = greets ? geometry.GreetingSize : geometry.ShapeSize(shown);
        var top = greets ? NotchGeometry.OpenTopRadius : NotchGeometry.TopRadius(shown);
        var bottom = greets ? NotchGeometry.GreetingBottomRadius : NotchGeometry.BottomRadius(shown, model.Theme.CornerRadius);
        if (jump)
        {
            motion.Jump((float)size.Width, (float)size.Height, (float)top, (float)bottom);
            UpdateRegion();
            return;
        }
        if (slide)
        {
            motion.SlideTo((float)size.Width, (float)size.Height, (float)top, (float)bottom, OnSettled);
            UpdateRegion();
            return;
        }
        var reduceMotion = !model.Look.AnimationsEnabled;
        motion.MoveTo((float)size.Width, (float)size.Height, (float)top, (float)bottom,
            reduceMotion ? null : spring, OnSettled);
        UpdateRegion();
    }

    private void OnSettled()
    {
        UpdateRegion();
        RecheckPointer();
    }

    /// <summary>
    /// The Mac's transitions: content materializes once the shape is mostly open (0.26 s
    /// ease-out after 0.1 s, from 96 % at the top) and fades out fast on close; the palms,
    /// edge, shadow and floating tab bar come and go with the panel.
    /// </summary>
    private void ShowContent(bool open, bool animate)
    {
        if (!open)
        {
            // Typing in a widget ends with the panel.
            ReturnKeyboard();
        }
        panel.IsHitTestVisible = open;
        panel.SetOpen(open);
        tabBar.IsHitTestVisible = open;
        edge.SetVisible(open, animate);
        fill.SetShadow(open && model.Theme.Shadow, animate);
        contentVisual.CenterPoint = new Vector3((float)panel.Width / 2, 0, 0);
        var compositor = contentVisual.Compositor;
        if (!animate)
        {
            contentVisual.StopAnimation("Opacity");
            contentVisual.StopAnimation("Scale");
            sceneryVisual.StopAnimation("Opacity");
            contentVisual.Opacity = open ? 1 : 0;
            contentVisual.Scale = Vector3.One;
            sceneryVisual.Opacity = open ? 1 : 0;
        }
        else if (open)
        {
            contentVisual.StartAnimation("Opacity", motion.Ease(1, 0.26, delay: 0.1));
            var grow = compositor.CreateVector3KeyFrameAnimation();
            grow.InsertKeyFrame(0, new Vector3(0.96f, 0.96f, 1));
            grow.InsertKeyFrame(1, Vector3.One, compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
            grow.Duration = TimeSpan.FromSeconds(0.26);
            grow.DelayTime = TimeSpan.FromSeconds(0.1);
            grow.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            contentVisual.StartAnimation("Scale", grow);
            sceneryVisual.StartAnimation("Opacity", motion.Ease(1, 0.3));
        }
        else
        {
            contentVisual.StartAnimation("Opacity", EaseIn(0, 0.08));
            sceneryVisual.StartAnimation("Opacity", EaseIn(0, 0.12));
        }
        UpdateTabBar(animate);
    }

    /// <summary>A bar of its own comes in under the open panel: fading, from 10 above and 90 %.</summary>
    private void UpdateTabBar(bool animate)
    {
        var visible = shown.IsOpen() && geometry.HasFloatingTabBar;
        tabBar.Visibility = geometry.HasFloatingTabBar ? Visibility.Visible : Visibility.Collapsed;
        var compositor = tabBarVisual.Compositor;
        tabBarVisual.CenterPoint = new Vector3((float)tabBar.ActualWidth / 2, 0, 0);
        if (!animate)
        {
            tabBarVisual.StopAnimation("Opacity");
            tabBarVisual.StopAnimation("Scale");
            tabBarVisual.StopAnimation("Translation");
            tabBarVisual.Opacity = visible ? 1 : 0;
            tabBarVisual.Scale = Vector3.One;
            tabBarVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            return;
        }
        if (!visible)
        {
            tabBarVisual.StartAnimation("Opacity", EaseIn(0, 0.08));
            return;
        }
        var delay = TimeSpan.FromSeconds(0.08);
        var fade = motion.Ease(1, 0.2, delay: 0.08);
        tabBarVisual.Opacity = 0;
        tabBarVisual.StartAnimation("Opacity", fade);
        var drop = compositor.CreateSpringVector3Animation();
        drop.InitialValue = new Vector3(0, -10, 0);
        drop.FinalValue = Vector3.Zero;
        drop.Period = TimeSpan.FromSeconds(0.35);
        drop.DampingRatio = 0.85f;
        drop.DelayTime = delay;
        tabBarVisual.StartAnimation("Translation", drop);
        var grow = compositor.CreateSpringVector3Animation();
        grow.InitialValue = new Vector3(0.9f, 0.9f, 1);
        grow.FinalValue = Vector3.One;
        grow.Period = TimeSpan.FromSeconds(0.35);
        grow.DampingRatio = 0.85f;
        grow.DelayTime = delay;
        tabBarVisual.StartAnimation("Scale", grow);
    }

    private ScalarKeyFrameAnimation EaseIn(float value, double seconds)
    {
        var compositor = contentVisual.Compositor;
        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(1, value, compositor.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0), new Vector2(1, 1)));
        animation.Duration = TimeSpan.FromSeconds(seconds);
        return animation;
    }

    private void SetUpInput()
    {
        swipeEnd.Interval = TimeSpan.FromMilliseconds(140);
        swipeEnd.IsRepeating = false;
        swipeEnd.Tick += (_, _) =>
        {
            if (swipe.End() is { } travel)
            {
                panel.EndDrag(TabSwipeTracker.Step(travel));
            }
        };
        root.PointerEntered += (_, e) => Track(e);
        root.PointerMoved += (_, e) => Track(e);
        root.PointerExited += (_, _) => SetPointerInside(false);
        root.PointerPressed += OnPointerPressed;
        root.PointerWheelChanged += OnWheel;
        SetUpDrag();
    }

    private void Track(PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(root).Position;
        var inside = geometry.HoverRect(ShownState).Contains(point.X, point.Y);
        if (inside != pointerInside)
        {
            SetPointerInside(inside);
        }
        else if (inside)
        {
            driver.Send(NotchEvent.PointerMoved);
        }
    }

    private void SetPointerInside(bool inside)
    {
        // A hidden notch (paused, full screen) can still get queued pointer events.
        if (inside == pointerInside || (menuOpen && !inside) || (inside && isHidden))
        {
            return;
        }
        pointerInside = inside;
        live.IsPointerOver = inside;
        driver.Send(inside ? NotchEvent.PointerEntered : NotchEvent.PointerExited);
    }

    /// <summary>A widget's menu, under the pointer; the panel stays open while it's up.</summary>
    private void ShowWidgetMenu(IReadOnlyList<MenuEntry> entries)
    {
        if (entries.Count == 0 || !Native.GetCursorPos(out var cursor))
        {
            return;
        }
        SetPointerInside(true);
        menuOpen = true;
        MenuRequested?.Invoke(cursor.X, cursor.Y, entries);
    }

    /// <summary>Cumba's menu closed; the pointer may have left meanwhile.</summary>
    public void OnMenuClosed()
    {
        if (!menuOpen)
        {
            return;
        }
        menuOpen = false;
        RecheckPointer();
    }

    /// <summary>One check of the pointer after the shape or the region changed, not a poll.</summary>
    private void RecheckPointer()
    {
        if (!Native.GetCursorPos(out var cursor) || !Native.GetWindowRect(hwnd, out var window))
        {
            return;
        }
        var x = (cursor.X - window.Left) / scale;
        var y = (cursor.Y - window.Top) / scale;
        SetPointerInside(!isHidden && geometry.HoverRect(ShownState).Contains(x, y));
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(root);
        if (point.Properties.IsRightButtonPressed)
        {
            e.Handled = true;
            // The panel stays open while its menu is up.
            SetPointerInside(true);
            if (Native.GetCursorPos(out var cursor))
            {
                menuOpen = true;
                MenuRequested?.Invoke(cursor.X, cursor.Y, null);
            }
            return;
        }
        if (point.Properties.IsLeftButtonPressed && geometry.ShapeRect(ShownState).Contains(point.Position.X, point.Position.Y))
        {
            driver.Send(NotchEvent.Clicked);
        }
    }

    /// <summary>A sideways two-finger swipe moves the pages with the fingers.</summary>
    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if (!shown.IsOpen() || tabs.Tabs.Count < 2 || !panel.AllowsSwipes)
        {
            return;
        }
        var properties = e.GetCurrentPoint(root).Properties;
        var (dx, dy) = TabSwipeTracker.FingerDelta(properties.MouseWheelDelta, properties.IsHorizontalMouseWheel);
        if (swipe.Move(dx, dy) is { } travel)
        {
            panel.Drag(travel);
            e.Handled = true;
        }
        swipeEnd.Stop();
        swipeEnd.Start();
    }
}
