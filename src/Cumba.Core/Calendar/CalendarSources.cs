using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cumba.Core.Themes;

namespace Cumba.Core.Ics;

/// <summary>One saved ICS address: its key in the Credential Locker and the color it's shown in.</summary>
public sealed record IcsSource(string Id, HexColor? Color);

/// <summary>
/// The Calendar widget's ICS addresses as settings.json keeps them: ids and colors only,
/// never the addresses, which stay in Windows' Credential Locker under their id.
/// </summary>
public static class IcsSources
{
    /// <summary>The list in settings.json.</summary>
    public const string Key = "calendar.icsSources";

    /// <summary>Before several addresses, one was saved under this id with this flag set.</summary>
    public const string OldId = "ics";
    public const string OldFlagKey = "calendar.icsAddressSet";

    /// <summary>Addresses one widget reads at most.</summary>
    public const int Max = 8;

    /// <summary>The colors new addresses take in turn, the Mac's calendar colors on the dark notch.</summary>
    public static readonly IReadOnlyList<HexColor> Palette =
    [
        ThemeLook.SystemBlue, ThemeLook.SystemGreen, ThemeLook.SystemOrange, ThemeLook.SystemPurple,
        ThemeLook.SystemPink, ThemeLook.SystemRed, new(0xFF, 0xD6, 0x0A), new(0x64, 0xD2, 0xFF),
    ];

    /// <summary>The saved list; the one address of earlier versions counts as the first.</summary>
    public static IReadOnlyList<IcsSource> Read(JsonNode? node, bool oldFlag)
    {
        var list = new List<IcsSource>();
        if (node is JsonArray array)
        {
            foreach (var item in array.OfType<JsonObject>())
            {
                if (item["id"] is JsonValue id && id.TryGetValue<string>(out var text) && IsId(text) && list.All(s => s.Id != text))
                {
                    var color = item["color"] is JsonValue c && c.TryGetValue<string>(out var hex) ? HexColor.Parse(hex) : null;
                    list.Add(new IcsSource(text, color));
                }
            }
        }
        else if (oldFlag)
        {
            list.Add(new IcsSource(OldId, null));
        }
        return list.Take(Max).ToList();
    }

    public static JsonArray Write(IEnumerable<IcsSource> sources) =>
        new(sources.Select(s => (JsonNode?)new JsonObject
        {
            ["id"] = s.Id,
            ["color"] = s.Color is { } c ? c.Hex : null,
        }).ToArray());

    /// <summary>A new address's id, "ics-" and 8 random hex digits.</summary>
    public static string NewId() => "ics-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    /// <summary>The color a source is shown in: its own, or the palette's in its turn.</summary>
    public static HexColor ColorOf(IReadOnlyList<IcsSource> sources, IcsSource source) =>
        source.Color ?? Palette[Math.Max(0, sources.ToList().IndexOf(source)) % Palette.Count];

    private static bool IsId(string text) =>
        text == OldId || (text.StartsWith("ics-", StringComparison.Ordinal) && text.Length == 12 && text[4..].All(char.IsAsciiHexDigitLower));
}
