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
        ["battery.75percent"] = ("\uEBA8", "\uEBA8"),
        ["target"] = ("\uF272", "\uF272"),
        ["cup.and.saucer"] = ("\uEC32", "\uEC32"),
        ["cpu"] = ("\uEEA1", "\uEEA1"),
        ["doc.on.clipboard"] = ("\uE77F", "\uE77F"),
        ["web.camera"] = ("\uE8B8", "\uE8B8"),
        ["text.aligncenter"] = ("\uE8E3", "\uE8E3"),
        ["square.stack.3d.up"] = ("\uE81E", "\uE81E"),
        ["quote.bubble"] = ("\uE90A", "\uE90A"),
        ["checklist"] = ("\uE9D5", "\uE9D5"),
        ["note.text"] = ("\uE70B", "\uE70B"),
        ["pin"] = ("", ""),
    };

    public static string Glyph(string symbol, bool filled = false)
    {
        var glyphs = Glyphs.GetValueOrDefault(symbol, Glyphs["square.grid.2x2"]);
        return filled ? glyphs.Filled : glyphs.Outline;
    }
}
