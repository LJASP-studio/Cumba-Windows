using Cumba.Core.Themes;

namespace Cumba.Core.Notch;

/// <summary>A rectangle in device-independent pixels, origin at the top left, y down.</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2;

    public bool Contains(double x, double y) => x >= Left && x < Right && y >= Top && y < Bottom;

    public DipRect Inflate(double dx, double dy) => new(X - dx, Y - dy, Width + 2 * dx, Height + 2 * dy);

    /// <summary>Whole device pixels that cover this rect at a scale (1 is 96 DPI).</summary>
    public PixelRect ToPixels(double scale)
    {
        var left = (int)Math.Floor(Left * scale + 1e-6);
        var top = (int)Math.Floor(Top * scale + 1e-6);
        var right = (int)Math.Ceiling(Right * scale - 1e-6);
        var bottom = (int)Math.Ceiling(Bottom * scale - 1e-6);
        return new PixelRect(left, top, right - left, bottom - top);
    }
}

public readonly record struct DipSize(double Width, double Height);

/// <summary>A rectangle in device pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

/// <summary>Where the open panel's tabs are and how they look; the same five styles as on the Mac.</summary>
public enum TabBarStyle
{
    /// <summary>A bar of its own under the panel; the open tab shows its name.</summary>
    Compact,
    /// <summary>A bar of its own under the panel, with symbols only.</summary>
    Icons,
    /// <summary>Inside the panel, at its bottom.</summary>
    InPanel,
    /// <summary>Inside the panel, in its top row.</summary>
    Top,
    /// <summary>A small bar of dots under the panel.</summary>
    Dots,
}

public static class TabBarStyleExtensions
{
    /// <summary>Drawn as a bar of its own under the panel.</summary>
    public static bool IsFloating(this TabBarStyle style) =>
        style is TabBarStyle.Compact or TabBarStyle.Icons or TabBarStyle.Dots;
}

/// <summary>
/// Sizes of the notch and the panel inside the notch window, in DIPs. A pure value so it can
/// be tested. Windows has no camera housing, so the notch is always drawn by the app, like
/// the Mac app's virtual notch: a band at the top center of the screen.
/// </summary>
public sealed record NotchGeometry
{
    /// <summary>Size of the drawn notch before the closed growth, as the Mac's virtual notch.</summary>
    public static readonly DipSize BaseNotch = new(200, 24);

    /// <summary>Room for the expanded panel's shadow, part of the fixed window size.</summary>
    public const double ShadowMargin = 24;

    /// <summary>Added to the panel's height when the tabs sit at its bottom.</summary>
    public const double BottomTabBarHeight = 36;

    /// <summary>Room under the open panel for a tab bar of its own: the gap, the bar and its shadow.</summary>
    public const double FloatingTabBarRoom = 52;

    /// <summary>Gap between the open panel and a tab bar of its own.</summary>
    public const double FloatingTabBarGap = 8;

    /// <summary>Extra horizontal room around the closed notch that still counts as hovering it.</summary>
    public const double HoverMargin = 8;

    public const double ClosedTopRadius = 6;
    public const double OpenTopRadius = 14;
    public const double ClosedBottomRadius = 10;

    /// <param name="openWidth">The open panel's width for the open tab (PanelWidths.ForTab); the panel size's width when null.</param>
    /// <param name="largestOpenWidth">The widest the open panel gets for any tab, so the window fits it and keeps its size between tabs.</param>
    /// <param name="openHeight">A taller open panel a widget asked for (PanelHeights.ForTab); never below the panel size's.</param>
    /// <param name="largestOpenHeight">The tallest the open panel gets for any tab, so the window fits it.</param>
    public NotchGeometry(
        PanelSize size, TabBarStyle tabBarStyle, int tabCount, double? openWidth = null, double? largestOpenWidth = null,
        double? openHeight = null, double? largestOpenHeight = null)
    {
        Size = size.Normalized();
        TabBarStyle = tabBarStyle;
        TabCount = tabCount;
        OpenWidth = Math.Max(openWidth ?? Size.Width, BaseNotch.Width);
        LargestOpenWidth = Math.Max(largestOpenWidth ?? OpenWidth, OpenWidth);
        OpenHeight = Math.Max(openHeight ?? 0, BaseOpenHeight);
        LargestOpenHeight = Math.Max(largestOpenHeight ?? OpenHeight, OpenHeight);
    }

    public double OpenWidth { get; }

    public double LargestOpenWidth { get; }

    public double OpenHeight { get; }

    public double LargestOpenHeight { get; }

    /// <summary>The open panel's height for the panel size, before any widget asks for more.</summary>
    public double BaseOpenHeight =>
        Math.Max(Size.Height, BaseNotch.Height) + (ShowsTabBar && TabBarStyle == TabBarStyle.InPanel ? BottomTabBarHeight : 0);

    /// <summary>
    /// The open panel's height around its widgets, as the Mac's: the band beside the notch,
    /// the gap above the widgets, and the bottom padding or the tab bar inside the panel.
    /// </summary>
    public double ContentChrome =>
        ClosedSize.Height + 8 + (ShowsTabBar && TabBarStyle == TabBarStyle.InPanel ? 4 + BottomTabBarHeight : 14);

    public PanelSize Size { get; }
    public TabBarStyle TabBarStyle { get; }
    public int TabCount { get; }

    /// <summary>The tab bar shows only with more than one tab.</summary>
    public bool ShowsTabBar => TabCount > 1;

    public bool HasFloatingTabBar => ShowsTabBar && TabBarStyle.IsFloating();

    public double TabBarRoom => HasFloatingTabBar ? FloatingTabBarRoom : 0;

    public DipSize ClosedSize => new(
        BaseNotch.Width + Size.ClosedWidth * 2,
        BaseNotch.Height + Size.ClosedHeight);

    /// <summary>Width of each side of the peek; never narrower than the closed notch.</summary>
    public double PeekSideWidth => Math.Max(Size.IndicatorWidth, Size.ClosedWidth);

    /// <summary>The Mac's notification under the notch: the peek grows to this width at least, and this much taller.</summary>
    public const double NotificationWidth = 440;
    public const double NotificationHeight = 62;

    /// <summary>A notification is open under the peek (an agent is done, asks or waits).</summary>
    public bool ShowsNotification { get; init; }

    /// <summary>The peek's row beside the notch, without a notification under it.</summary>
    public DipSize PeekRowSize => new(BaseNotch.Width + PeekSideWidth * 2, ClosedSize.Height);

    public DipSize PeekSize => ShowsNotification
        ? new(Math.Max(PeekRowSize.Width, NotificationWidth), PeekRowSize.Height + NotificationHeight)
        : PeekRowSize;

    public DipSize OpenSize => new(OpenWidth, OpenHeight);

    /// <summary>The Mac's greeting: the closed notch opens to make room for "hello" under it.</summary>
    public DipSize GreetingSize => new(Math.Max(ClosedSize.Width + 120, 340), ClosedSize.Height + 132);

    /// <summary>The greeting's corners: the open panel's flare at the top, 26 at the bottom.</summary>
    public const double GreetingBottomRadius = 26;

    /// <summary>The word's box, as the Mac's: 260 by 120, four below the closed notch.</summary>
    public static readonly DipSize HelloSize = new(260, 120);

    public DipRect GreetingRect => new((CanvasSize.Width - GreetingSize.Width) / 2, 0, GreetingSize.Width, GreetingSize.Height);

    public DipRect HelloRect => new((CanvasSize.Width - HelloSize.Width) / 2, ClosedSize.Height + 4, HelloSize.Width, HelloSize.Height);

    /// <summary>The window region while greeting: the shape and its shadow.</summary>
    public DipRect GreetingRegion
    {
        get
        {
            var rect = GreetingRect;
            return new DipRect(rect.X - ShadowMargin, 0, rect.Width + 2 * ShadowMargin, rect.Height + ShadowMargin);
        }
    }

    public DipSize ShapeSize(NotchState state) => state switch
    {
        NotchState.Closed => ClosedSize,
        NotchState.Peek => PeekSize,
        _ => OpenSize,
    };

    /// <summary>
    /// The window never changes size: it fits the largest shape plus its shadow, and the
    /// floating tab bar under the open panel. State changes only animate the shape inside it.
    /// </summary>
    public DipSize CanvasSize
    {
        get
        {
            // Room for a notification always, so one coming or going never sizes the window again.
            var peek = PeekRowSize.Width;
            var width = Math.Max(Math.Max(LargestOpenWidth, Math.Max(peek, NotificationWidth)), Math.Max(ClosedSize.Width, GreetingSize.Width)) + ShadowMargin * 2;
            var height = Math.Max(Math.Max(LargestOpenHeight, PeekRowSize.Height + NotificationHeight), GreetingSize.Height) + Math.Max(ShadowMargin, TabBarRoom);
            return new DipSize(width, height);
        }
    }

    /// <summary>The shape inside the canvas: centered, hanging from the top edge.</summary>
    public DipRect ShapeRect(NotchState state)
    {
        var size = ShapeSize(state);
        return new DipRect((CanvasSize.Width - size.Width) / 2, 0, size.Width, size.Height);
    }

    /// <summary>Where the floating tab bar may sit: under the open panel, the canvas's full width.</summary>
    public DipRect FloatingTabBarArea
    {
        get
        {
            var open = ShapeRect(NotchState.Expanded);
            return new DipRect(0, open.Bottom + FloatingTabBarGap, CanvasSize.Width, Math.Max(0, TabBarRoom - FloatingTabBarGap));
        }
    }

    /// <summary>Area where the pointer counts as being over the panel.</summary>
    public DipRect HoverRect(NotchState state)
    {
        var rect = ShapeRect(state);
        if (!state.IsOpen())
        {
            return rect.Inflate(HoverMargin, 0);
        }
        return rect with { Height = rect.Height + TabBarRoom };
    }

    /// <summary>
    /// The window region: only it receives the mouse, everything else falls through to the
    /// window underneath. While opening, the spring may overshoot, so the whole canvas;
    /// while closing (critically damped) the open area is enough.
    /// </summary>
    public DipRect RegionRect(NotchState state, bool isAnimating)
    {
        if (isAnimating && state.IsOpen())
        {
            return new DipRect(0, 0, CanvasSize.Width, CanvasSize.Height);
        }
        if (isAnimating)
        {
            return HoverRect(NotchState.Expanded);
        }
        return HoverRect(state);
    }

    /// <summary>Radius of the outward flare where the shape meets the top edge.</summary>
    public static double TopRadius(NotchState state) => state.IsOpen() ? OpenTopRadius : ClosedTopRadius;

    /// <summary>Radius of the bottom corners; the open panel takes the theme's.</summary>
    public static double BottomRadius(NotchState state, double themeCornerRadius) =>
        state.IsOpen() ? themeCornerRadius : ClosedBottomRadius;

    /// <summary>Radii a shape of this size can draw, as the Mac's NotchShape clamps them.</summary>
    public static (double Top, double Bottom) ClampRadii(double width, double height, double top, double bottom)
    {
        var t = Math.Max(0, Math.Min(top, Math.Min(width / 4, height / 2)));
        var b = Math.Max(0, Math.Min(bottom, Math.Min(width / 2 - t, height - t)));
        return (t, b);
    }

    /// <summary>
    /// Where the window goes on a monitor, in pixels: centered, hanging from the top of the
    /// work area, so a taskbar at the top keeps its place above the notch.
    /// </summary>
    public PixelRect WindowPlacement(PixelRect monitor, PixelRect workArea, double scale)
    {
        var width = (int)Math.Ceiling(CanvasSize.Width * scale - 1e-6);
        var height = (int)Math.Ceiling(CanvasSize.Height * scale - 1e-6);
        var x = monitor.X + (monitor.Width - width) / 2;
        var top = workArea.Y > monitor.Y && workArea.Y < monitor.Bottom ? workArea.Y : monitor.Y;
        return new PixelRect(x, top, width, height);
    }
}
