namespace Cumba.Core.Welcome;

/// <summary>
/// Where Cumba runs from, for the welcome window's warning (the Mac's "Move Cumba to your
/// Applications folder"): a program opened from inside a zip runs from a copy in the Temp
/// folder, which goes away, and the agents' hooks would point there.
/// </summary>
public static class RunPlace
{
    /// <summary>
    /// File Explorer copies it to a folder in Temp named after the zip ("Temp1_Cumba.zip"),
    /// 7-Zip to one starting with "7zO", WinRAR to one starting with "Rar$".
    /// </summary>
    public static bool IsInsideZip(string folder, string temp)
    {
        var root = Clean(temp);
        var path = Clean(folder);
        if (root.Length == 0 || !path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return path[(root.Length + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Any(part =>
            part.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || part.StartsWith("7zO", StringComparison.Ordinal)
            || part.StartsWith("Rar$", StringComparison.Ordinal));
    }

    private static string Clean(string path) => path.Replace('/', '\\').TrimEnd('\\');
}
