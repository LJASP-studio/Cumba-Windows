using System.Text.Json;

namespace Cumba.Shell;

/// <summary>The two palm silhouettes as SVG path data, from the Mac app's artwork.</summary>
internal sealed record PalmShapes(double Width, double Height, string Leading, string Trailing)
{
    public static readonly PalmShapes None = new(1, 1, "", "");

    public static PalmShapes Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var box = root.GetProperty("viewBox").EnumerateArray().Select(v => v.GetDouble()).ToArray();
        return new PalmShapes(
            box[2], box[3], root.GetProperty("leading").GetString() ?? "", root.GetProperty("trailing").GetString() ?? "");
    }
}
