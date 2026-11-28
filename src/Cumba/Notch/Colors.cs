using Cumba.Core.Themes;
using Windows.UI;

namespace Cumba.Notch;

internal static class ColorExtensions
{
    public static Color ToColor(this HexColor color) => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    public static Color ToColor(this HexColor color, double opacity) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.Red, color.Green, color.Blue);
}
