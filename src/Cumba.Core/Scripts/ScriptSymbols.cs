namespace Cumba.Core.Scripts;

/// <summary>
/// The SF Symbol names scripts send, drawn with Segoe Fluent Icons. The Mac takes any SF
/// Symbol; Windows has its own icons, so the common ones are matched here. Like an unknown
/// name on the Mac, any other becomes the terminal.
/// </summary>
public static class ScriptSymbols
{
    public const string Fallback = "terminal";

    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.Ordinal)
    {
        ["terminal"] = "",
        ["hammer"] = "",
        ["wrench"] = "",
        ["wrench.and.screwdriver"] = "",
        ["checkmark"] = "",
        ["checkmark.circle"] = "",
        ["xmark"] = "",
        ["xmark.circle"] = "",
        ["exclamationmark.triangle"] = "",
        ["exclamationmark.circle"] = "",
        ["info.circle"] = "",
        ["bell"] = "",
        ["clock"] = "",
        ["timer"] = "",
        ["stopwatch"] = "",
        ["hourglass"] = "",
        ["arrow.down"] = "",
        ["arrow.down.circle"] = "",
        ["arrow.up"] = "",
        ["arrow.up.circle"] = "",
        ["arrow.clockwise"] = "",
        ["arrow.triangle.2.circlepath"] = "",
        ["cloud"] = "",
        ["icloud"] = "",
        ["gear"] = "",
        ["gearshape"] = "",
        ["play"] = "",
        ["pause"] = "",
        ["stop"] = "",
        ["bolt"] = "",
        ["star"] = "",
        ["heart"] = "",
        ["cpu"] = "",
        ["folder"] = "",
        ["doc"] = "",
        ["doc.on.doc"] = "",
        ["envelope"] = "",
        ["globe"] = "",
        ["lock"] = "",
        ["flag"] = "",
        ["message"] = "",
        ["bubble.left"] = "",
        ["trash"] = "",
        ["plus"] = "",
        ["minus"] = "",
        ["power"] = "",
        ["wifi"] = "",
        ["display"] = "",
        ["desktopcomputer"] = "",
        ["shippingbox"] = "",
        ["person"] = "",
        ["person.2"] = "",
        ["hand.thumbsup"] = "",
        ["hand.thumbsdown"] = "",
        ["photo"] = "",
        ["video"] = "",
        ["mic"] = "",
        ["location"] = "",
        ["ant"] = "",
        ["ladybug"] = "",
        ["cup.and.saucer"] = "",
    };

    /// <summary>
    /// The name to draw: the name itself when it has a glyph, else the same name without
    /// ".fill" or ".circle" (Fluent icons come in one weight), else the terminal.
    /// </summary>
    public static string Known(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 60)
        {
            return Fallback;
        }
        foreach (var candidate in Candidates(name))
        {
            if (Glyphs.ContainsKey(candidate))
            {
                return candidate;
            }
        }
        return Fallback;
    }

    /// <summary>The Segoe Fluent Icons glyph of a name <see cref="Known"/> gave.</summary>
    public static string Glyph(string name) => Glyphs.GetValueOrDefault(name, Glyphs[Fallback]);

    private static IEnumerable<string> Candidates(string name)
    {
        yield return name;
        var plain = name.EndsWith(".fill", StringComparison.Ordinal) ? name[..^5] : name;
        yield return plain;
        if (plain.EndsWith(".circle", StringComparison.Ordinal))
        {
            yield return plain[..^7];
        }
    }
}
