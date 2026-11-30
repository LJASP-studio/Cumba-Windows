namespace Cumba.Core.Agents;

/// <summary>
/// Paths as agents send them on Windows: "C:\Users\me\app", sometimes with forward slashes.
/// Only string work; nothing here touches the disk.
/// </summary>
public static class AgentPaths
{
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>The last part of a path, e.g. "app" for "C:\Users\me\app\"; "" for none.</summary>
    public static string LastComponent(string path)
    {
        var trimmed = path.TrimEnd(Separators);
        var index = trimmed.LastIndexOfAny(Separators);
        return index < 0 ? trimmed : trimmed[(index + 1)..];
    }

    /// <summary>The folder a path is in; null at the top.</summary>
    public static string? Parent(string path)
    {
        var trimmed = path.TrimEnd(Separators);
        var index = trimmed.LastIndexOfAny(Separators);
        if (index <= 0)
        {
            return null;
        }
        var parent = trimmed[..index];
        // "C:" alone is the drive's root.
        return parent.Length == 2 && parent[1] == ':' ? parent + "\\" : parent;
    }

    /// <summary>
    /// A full path with "." and ".." resolved the way Windows resolves it, so a path can't look
    /// like it stays inside a folder when it doesn't. Relative or malformed paths stay as given.
    /// </summary>
    public static string Standardized(string path)
    {
        try
        {
            return Path.IsPathFullyQualified(path) ? Path.GetFullPath(path) : path;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    /// <summary>The part of <paramref name="path"/> inside <paramref name="root"/>, or null when it isn't inside.</summary>
    public static string? Inside(string path, string root)
    {
        var folder = root.TrimEnd(Separators);
        if (folder.Length == 0 || path.Length <= folder.Length + 1)
        {
            return null;
        }
        // Windows paths don't tell case apart.
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !Separators.Contains(path[folder.Length]))
        {
            return null;
        }
        return path[(folder.Length + 1)..];
    }
}
