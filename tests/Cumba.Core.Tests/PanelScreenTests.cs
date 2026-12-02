using Cumba.Core.Notch;

namespace Cumba.Core.Tests;

public static class PanelScreenTests
{
    private static readonly ScreenCandidate External = new(IsPrimary: true, IsBuiltIn: false);
    private static readonly ScreenCandidate Laptop = new(IsPrimary: false, IsBuiltIn: true);
    private static readonly ScreenCandidate Second = new(IsPrimary: false, IsBuiltIn: false);

    [Test]
    public static void TheBuiltInDisplayWinsEvenWhenAnotherIsMain()
    {
        Expect.Equal(1, PanelScreens.Choose([External, Laptop], PanelScreen.BuiltIn, pointerScreen: 0));
    }

    [Test]
    public static void WithoutABuiltInDisplayTheMainOneIsUsed()
    {
        Expect.Equal(1, PanelScreens.Choose([Second, External], PanelScreen.BuiltIn, pointerScreen: null));
    }

    [Test]
    public static void MainAndPointerPickTheirOwn()
    {
        Expect.Equal(0, PanelScreens.Choose([External, Laptop], PanelScreen.Main, pointerScreen: 1));
        Expect.Equal(1, PanelScreens.Choose([External, Laptop], PanelScreen.Pointer, pointerScreen: 1));
        // An unknown pointer display falls back to the main one.
        Expect.Equal(0, PanelScreens.Choose([External, Laptop], PanelScreen.Pointer, pointerScreen: 5));
        Expect.Equal(-1, PanelScreens.Choose([], PanelScreen.Main, pointerScreen: null));
    }

    [Test]
    public static void RawValuesAreTheMacs()
    {
        Expect.Equal("notched", PanelScreens.RawValue(PanelScreen.BuiltIn));
        Expect.Equal(PanelScreen.Pointer, PanelScreens.Parse("pointer"));
        Expect.Equal(PanelScreen.Main, PanelScreens.Parse("main"));
        Expect.Equal(PanelScreen.BuiltIn, PanelScreens.Parse(null));
        Expect.Equal(PanelScreen.BuiltIn, PanelScreens.Parse("other"));
    }
}

public static class WidgetStyleTests
{
    [Test]
    public static void LinesUnlessCardsWereChosen()
    {
        Expect.Equal(Cumba.Core.Widgets.WidgetStyle.Lines, Cumba.Core.Widgets.WidgetStyles.Parse(null));
        Expect.Equal(Cumba.Core.Widgets.WidgetStyle.Cards, Cumba.Core.Widgets.WidgetStyles.Parse("cards"));
        Expect.Equal("cards", Cumba.Core.Widgets.WidgetStyles.RawValue(Cumba.Core.Widgets.WidgetStyle.Cards));
    }
}
