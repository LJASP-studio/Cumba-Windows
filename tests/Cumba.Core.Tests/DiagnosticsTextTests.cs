using Cumba.Core.Diagnostics;

namespace Cumba.Core.Tests;

public static class DiagnosticsTextTests
{
    [Test]
    public static void AScreenLineSaysSizeScaleAndWhatItIs()
    {
        Expect.Equal("Screen 1: 2560×1600 @150%, main, built-in, notch",
            DiagnosticsText.Screen(0, new ScreenFacts(2560, 1600, 144, IsPrimary: true, IsBuiltIn: true, HasNotch: true)));
        Expect.Equal("Screen 2: 1920×1080 @100%",
            DiagnosticsText.Screen(1, new ScreenFacts(1920, 1080, 96, IsPrimary: false, IsBuiltIn: false, HasNotch: false)));
    }

    [Test]
    public static void SecondsUseAPointInEveryLanguage()
    {
        Expect.Equal("0.15s", DiagnosticsText.Seconds(0.15));
        Expect.Equal("2s", DiagnosticsText.Seconds(2));
    }
}
