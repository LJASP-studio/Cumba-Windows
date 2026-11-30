using Cumba.Core.Themes;

namespace Cumba.Core.Media;

/// <summary>The media card's glow: the artwork's average color, lifted a little so it reads on black (the Mac's rule).</summary>
public static class ArtworkColor
{
    /// <param name="bgra">Pixels in blue, green, red, alpha order, as Windows decodes them.</param>
    public static HexColor? Average(ReadOnlySpan<byte> bgra)
    {
        long b = 0, g = 0, r = 0;
        var count = bgra.Length / 4;
        if (count == 0)
        {
            return null;
        }
        for (var i = 0; i < count * 4; i += 4)
        {
            b += bgra[i];
            g += bgra[i + 1];
            r += bgra[i + 2];
        }
        return new HexColor(Lift(r / count), Lift(g / count), Lift(b / count));
    }

    private static byte Lift(long value) => (byte)Math.Min(255, value * 1.25 + 20);
}
