using System.Globalization;

namespace Cumba.Core.Diagnostics;

/// <summary>A display as the diagnostics report describes it.</summary>
/// <param name="Dpi">Its effective DPI (96 is 100%).</param>
/// <param name="HasNotch">The notch is on this display.</param>
public readonly record struct ScreenFacts(int Width, int Height, uint Dpi, bool IsPrimary, bool IsBuiltIn, bool HasNotch);

/// <summary>
/// The lines of "Copy Diagnostics" that need formatting, as the Mac writes its report: sizes,
/// scales and states only. Nothing personal (names, paths, tokens, addresses) goes in.
/// </summary>
public static class DiagnosticsText
{
    public static string Screen(int index, ScreenFacts screen)
    {
        var line = string.Create(CultureInfo.InvariantCulture,
            $"Screen {index + 1}: {screen.Width}×{screen.Height} @{Math.Round(screen.Dpi / 96.0 * 100)}%");
        if (screen.IsPrimary)
        {
            line += ", main";
        }
        if (screen.IsBuiltIn)
        {
            line += ", built-in";
        }
        if (screen.HasNotch)
        {
            line += ", notch";
        }
        return line;
    }

    /// <summary>Seconds as the Mac's report writes them: "0.15s".</summary>
    public static string Seconds(double seconds) => seconds.ToString("0.##", CultureInfo.InvariantCulture) + "s";
}
