using System.Globalization;

namespace Cumba.Core.Themes;

/// <summary>
/// sRGB color stored as <c>#RRGGBB</c> or <c>#RRGGBBAA</c> in theme files. Components are kept
/// as bytes so a color survives saving and loading unchanged.
/// </summary>
public readonly record struct HexColor(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
    /// <summary>Parses <c>#RRGGBB</c>, <c>#RRGGBBAA</c> or the same without <c>#</c>.</summary>
    public static HexColor? Parse(string? text)
    {
        if (text is null)
        {
            return null;
        }
        var digits = text.Trim();
        if (digits.StartsWith('#'))
        {
            digits = digits[1..];
        }
        if (digits.Length is not (6 or 8)
            || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }
        var hasAlpha = digits.Length == 8;
        var rgb = hasAlpha ? value >> 8 : value;
        return new HexColor(
            (byte)((rgb >> 16) & 0xFF),
            (byte)((rgb >> 8) & 0xFF),
            (byte)(rgb & 0xFF),
            hasAlpha ? (byte)(value & 0xFF) : (byte)255);
    }

    public string Hex
    {
        get
        {
            var rgb = string.Create(CultureInfo.InvariantCulture, $"#{Red:X2}{Green:X2}{Blue:X2}");
            return Alpha == 255 ? rgb : rgb + Alpha.ToString("X2", CultureInfo.InvariantCulture);
        }
    }

    public override string ToString() => Hex;

    /// <summary>WCAG relative luminance, 0 for black and 1 for white.</summary>
    public double Luminance
    {
        get
        {
            static double Linear(byte b)
            {
                var v = b / 255.0;
                return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(Red) + 0.7152 * Linear(Green) + 0.0722 * Linear(Blue);
        }
    }

    /// <summary>WCAG contrast ratio, from 1 (the same) to 21 (black and white).</summary>
    public double Contrast(HexColor other)
    {
        var lighter = Math.Max(Luminance, other.Luminance);
        var darker = Math.Min(Luminance, other.Luminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>
    /// A filled button of this color takes a black label instead of white when white falls
    /// below WCAG's 3:1 for controls and large text, as on the Mac (the blue accents keep white).
    /// </summary>
    public bool NeedsDarkInk => Contrast(new HexColor(0xFF, 0xFF, 0xFF)) < 3;

    /// <summary>This color moved towards another by a fraction, like SwiftUI's <c>mix(with:by:)</c>.</summary>
    public HexColor Mix(HexColor other, double fraction)
    {
        static byte Blend(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
        var t = Math.Clamp(fraction, 0, 1);
        return new HexColor(Blend(Red, other.Red, t), Blend(Green, other.Green, t), Blend(Blue, other.Blue, t), Blend(Alpha, other.Alpha, t));
    }

    public HexColor WithAlpha(double opacity) => this with { Alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255) };

    public static readonly HexColor Black = new(0, 0, 0);
    public static readonly HexColor White = new(255, 255, 255);
}
