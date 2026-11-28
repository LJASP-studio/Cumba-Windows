namespace Cumba.NotchPanel;

/// <summary>
/// The Mac's SF Symbol names in layout.json, drawn with Windows 11's Segoe Fluent Icons.
/// An unknown name gets the grid.
/// </summary>
internal static class SymbolMap
{
    public const string FontFamily = "Segoe Fluent Icons";

    private static readonly Dictionary<string, (string Outline, string Filled)> Glyphs = new()
    {
        ["house"] = ("", ""),
        ["star"] = ("", ""),
        ["music.note"] = ("", ""),
        ["calendar"] = ("", ""),
        ["timer"] = ("", ""),
        ["bolt"] = ("", ""),
        ["terminal"] = ("", ""),
        ["tray"] = ("", ""),
        ["camera"] = ("", ""),
        ["cloud.sun"] = ("", ""),
        ["square.grid.2x2"] = ("", ""),
        ["square.grid.3x3"] = ("", ""),
        ["pin"] = ("", ""),
    };

    public static string Glyph(string symbol, bool filled = false)
    {
        var glyphs = Glyphs.GetValueOrDefault(symbol, Glyphs["square.grid.2x2"]);
        return filled ? glyphs.Filled : glyphs.Outline;
    }
}
