using Cumba.Core.Layout;
using Cumba.Core.Notch;
using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

public static class PanelWidthsTests
{
    [Test]
    public static void ATabHoldsWhatFitsOnTheScreenNeverFewerThanSix()
    {
        // A unit is 89 wide in a 640 panel; each takes 99 with its gap.
        Expect.Near(89, PanelWidths.UnitWidth(640));
        Expect.Equal(14, PanelWidths.Capacity(640, 1600));
        Expect.Equal(18, PanelWidths.Capacity(640, 1920));
        Expect.Equal(11, PanelWidths.Capacity(640, 1280));
        Expect.Equal(6, PanelWidths.Capacity(640, 600));
    }

    [Test]
    public static void ThePanelIsAsWideAsTheTabsWidgets()
    {
        const double max = 1520;
        // Two 2-unit widgets: four units, as in a 640 panel.
        Expect.Near(442, PanelWidths.ForTab([2, 2], 640, max));
        // A lone widget gets four units for its detailed view; an empty tab the same.
        Expect.Near(442, PanelWidths.ForTab([1], 640, max));
        Expect.Near(442, PanelWidths.ForTab([], 640, max));
        // Six units are the chosen width; seven grow past it.
        Expect.Near(640, PanelWidths.ForTab([2, 2, 1, 1], 640, max));
        Expect.Near(739, PanelWidths.ForTab([2, 2, 1, 2], 640, max));
        // Never past the screen's room, never under 360.
        Expect.Near(max, PanelWidths.ForTab([2, 2, 2, 2, 2, 2, 2, 2, 2, 2], 640, max));
        Expect.Near(360, PanelWidths.ForTab([1], 360, max));
    }

    [Test]
    public static void TheWindowFitsTheWidestTabAndTheShapeStaysCentered()
    {
        var g = new NotchGeometry(new PanelSize(), TabBarStyle.Compact, 2, openWidth: 442, largestOpenWidth: 739);
        Expect.Equal(new DipSize(442, 190), g.OpenSize);
        Expect.Near(739 + 2 * NotchGeometry.ShadowMargin, g.CanvasSize.Width);
        var open = g.ShapeRect(NotchState.Expanded);
        Expect.Near(g.CanvasSize.Width / 2, open.CenterX);
        // Without widths it is the chosen panel width, as before.
        Expect.Equal(new DipSize(640, 190), new NotchGeometry(new PanelSize(), TabBarStyle.Compact, 1).OpenSize);
    }

    [Test]
    public static void AFullTabTakesMoreWhenTheScreenGivesMoreRoom()
    {
        var layout = TabLayout.Default("Home");
        foreach (var kind in new[] { "media", "timer", "calendar" })
        {
            Expect.True(layout.TryAddWidget(kind, "home", out layout));
        }
        Expect.False(layout.TryAddWidget("weather", "home", out _));
        Expect.True(layout.TryAddWidget("weather", "home", out layout, capacity: PanelWidths.Capacity(640, 1920)));
        Expect.SequenceEqual(new[] { "media", "timer", "calendar", "weather" }, layout.Tabs[0].Widgets);
    }
}
