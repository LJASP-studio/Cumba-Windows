using Cumba.Core.Notch;
using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

public static class GeometryTests
{
    private static NotchGeometry Make(TabBarStyle style = TabBarStyle.Compact, int tabs = 1, PanelSize? size = null) =>
        new(size ?? new PanelSize(), style, tabs);

    [Test]
    public static void ClosedNotchIsTheBaseNotchPlusItsGrowth()
    {
        var g = Make();
        Expect.Equal(new DipSize(216, 29), g.ClosedSize);
        Expect.Equal(new DipSize(640, 190), g.OpenSize);
    }

    [Test]
    public static void ShapesAreCenteredAndHangFromTheTop()
    {
        var g = Make();
        foreach (var state in Enum.GetValues<NotchState>())
        {
            var rect = g.ShapeRect(state);
            Expect.Equal(0, rect.Top);
            Expect.Near(g.CanvasSize.Width / 2, rect.CenterX);
        }
    }

    [Test]
    public static void CanvasFitsTheOpenPanelItsShadowAndAFloatingTabBar()
    {
        Expect.Equal(new DipSize(640 + 48, 190 + 24), Make().CanvasSize);
        var withBar = Make(TabBarStyle.Compact, tabs: 3);
        Expect.Equal(190 + NotchGeometry.FloatingTabBarRoom, withBar.CanvasSize.Height);
        Expect.True(withBar.HasFloatingTabBar);
    }

    [Test]
    public static void OneTabHidesTheTabBar()
    {
        var g = Make(TabBarStyle.InPanel, tabs: 1);
        Expect.False(g.ShowsTabBar);
        Expect.Equal(190.0, g.OpenSize.Height);
    }

    [Test]
    public static void TabsInThePanelMakeItTaller()
    {
        var g = Make(TabBarStyle.InPanel, tabs: 2);
        Expect.Equal(190 + NotchGeometry.BottomTabBarHeight, g.OpenSize.Height);
        Expect.Equal(0.0, g.TabBarRoom);
    }

    [Test]
    public static void ClosedHoverAreaReachesPastTheShapeOnBothSides()
    {
        var g = Make();
        var shape = g.ShapeRect(NotchState.Closed);
        var hover = g.HoverRect(NotchState.Closed);
        Expect.Equal(shape.Left - NotchGeometry.HoverMargin, hover.Left);
        Expect.Equal(shape.Right + NotchGeometry.HoverMargin, hover.Right);
        Expect.Equal(shape.Height, hover.Height);
    }

    [Test]
    public static void OpenHoverAreaIncludesTheFloatingTabBar()
    {
        var g = Make(TabBarStyle.Dots, tabs: 2);
        Expect.Equal(g.OpenSize.Height + NotchGeometry.FloatingTabBarRoom, g.HoverRect(NotchState.Expanded).Height);
    }

    [Test]
    public static void RegionIsTheWholeCanvasOnlyWhileOpening()
    {
        var g = Make();
        Expect.Equal(new DipRect(0, 0, g.CanvasSize.Width, g.CanvasSize.Height), g.RegionRect(NotchState.Expanded, isAnimating: true));
        Expect.Equal(g.HoverRect(NotchState.Expanded), g.RegionRect(NotchState.Closed, isAnimating: true));
        Expect.Equal(g.HoverRect(NotchState.Closed), g.RegionRect(NotchState.Closed, isAnimating: false));
        Expect.Equal(g.HoverRect(NotchState.Pinned), g.RegionRect(NotchState.Pinned, isAnimating: false));
    }

    [Test]
    public static void PixelsCoverTheRectAtEveryScale()
    {
        var rect = new DipRect(10.5, 0, 100.25, 30);
        Expect.Equal(new PixelRect(10, 0, 101, 30), rect.ToPixels(1));
        Expect.Equal(new PixelRect(13, 0, 126, 38), rect.ToPixels(1.25));
        Expect.Equal(new PixelRect(15, 0, 152, 45), rect.ToPixels(1.5));
    }

    [Test]
    public static void WindowHangsFromTheMonitorTopOrUnderATopTaskbar()
    {
        var g = Make();
        var monitor = new PixelRect(0, 0, 1920, 1080);
        var bottomTaskbar = new PixelRect(0, 0, 1920, 1032);
        var placed = g.WindowPlacement(monitor, bottomTaskbar, 1.5);
        Expect.Equal(0, placed.Y);
        Expect.Equal((1920 - placed.Width) / 2, placed.X);
        Expect.Equal(1032, placed.Width);
        var topTaskbar = new PixelRect(0, 48, 1920, 1032);
        Expect.Equal(48, g.WindowPlacement(monitor, topTaskbar, 1.5).Y);
    }

    [Test]
    public static void RadiiAreClampedToTheShape()
    {
        var (top, bottom) = NotchGeometry.ClampRadii(216, 29, 6, 10);
        Expect.Equal(6.0, top);
        Expect.Equal(10.0, bottom);
        (top, bottom) = NotchGeometry.ClampRadii(40, 20, 14, 60);
        Expect.Equal(10.0, top);
        Expect.Equal(10.0, bottom);
    }

    [Test]
    public static void PanelSizeIsClampedToItsRanges()
    {
        var size = new PanelSize { Width = 5000, Height = 10, TextScale = double.NaN, ClosedWidth = -3 }.Normalized();
        Expect.Equal(1000.0, size.Width);
        Expect.Equal(120.0, size.Height);
        Expect.Equal(0.9, size.TextScale);
        Expect.Equal(0.0, size.ClosedWidth);
    }

    [Test]
    public static void SwipeNeedsASidewaysMoveAndTheThreshold()
    {
        var tracker = new TabSwipeTracker();
        Expect.Equal(null, tracker.Move(-3, 0));
        Expect.Equal(-8.0, tracker.Move(-5, 0));
        Expect.Equal(-60.0, tracker.Move(-52, 0));
        var travel = tracker.End();
        Expect.Equal(-60.0, travel);
        Expect.Equal(1, TabSwipeTracker.Step(-60));
        Expect.Equal(-1, TabSwipeTracker.Step(60));
        Expect.Equal(null, TabSwipeTracker.Step(30));
    }

    [Test]
    public static void MostlyVerticalScrollingNeverSwipes()
    {
        var tracker = new TabSwipeTracker();
        Expect.Equal(null, tracker.Move(4, 8));
        Expect.Equal(null, tracker.Move(-80, 0));
        Expect.Equal(null, tracker.End());
        Expect.Equal(-10.0, tracker.Move(-10, 0));
    }

    [Test]
    public static void AHorizontalWheelToTheRightMovesTheFingersLeft()
    {
        var (dx, dy) = TabSwipeTracker.FingerDelta(120, isHorizontal: true);
        Expect.True(dx < 0);
        Expect.Equal(0.0, dy);
    }
}
