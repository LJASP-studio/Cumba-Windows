using Cumba.Core.Layout;
using Cumba.Core.Notch;
using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

public static class PanelHeightsTests
{
    [Test]
    public static void AWidgetThatFitsKeepsThePanelSize()
    {
        Expect.Equal(200.0, PanelHeights.ForTab(200, 60, null, 1080));
        Expect.Equal(200.0, PanelHeights.ForTab(200, 60, 120, 1080));
    }

    [Test]
    public static void ATallerWidgetGrowsThePanelUpToSixtyPercentOfTheScreen()
    {
        Expect.Equal(320.0, PanelHeights.ForTab(200, 60, 259.4, 1080));
        Expect.Equal(648.0, PanelHeights.ForTab(200, 60, 5000, 1080));
        // A short screen never makes the panel smaller than its size.
        Expect.Equal(200.0, PanelHeights.ForTab(200, 60, 5000, 300));
        Expect.Equal(200.0, PanelHeights.ForTab(200, 60, double.PositiveInfinity, 1080));
    }

    [Test]
    public static void TheGeometryTakesTheTallerPanelAndTheWindowTheTallest()
    {
        var size = new PanelSize();
        var plain = new NotchGeometry(size, TabBarStyle.Compact, 2);
        var tall = new NotchGeometry(size, TabBarStyle.Compact, 2, openHeight: plain.BaseOpenHeight + 100, largestOpenHeight: plain.BaseOpenHeight + 150);
        Expect.Equal(plain.BaseOpenHeight + 100, tall.OpenSize.Height);
        Expect.Equal(plain.CanvasSize.Height + 150, tall.CanvasSize.Height);
        // Never below the panel size's own height.
        Expect.Equal(plain.OpenSize.Height, new NotchGeometry(size, TabBarStyle.Compact, 2, openHeight: 10).OpenSize.Height);
        // The tab bar under the panel follows it down.
        Expect.Equal(plain.FloatingTabBarArea.Y + 100, tall.FloatingTabBarArea.Y);
    }

    [Test]
    public static void ChromeCountsTheBandTheGapAndTheBottom()
    {
        var size = new PanelSize();
        var floating = new NotchGeometry(size, TabBarStyle.Compact, 2);
        var inPanel = new NotchGeometry(size, TabBarStyle.InPanel, 2);
        Expect.Equal(floating.ClosedSize.Height + 22, floating.ContentChrome);
        Expect.Equal(inPanel.ClosedSize.Height + 48, inPanel.ContentChrome);
    }
}
