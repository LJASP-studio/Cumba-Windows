namespace Cumba.Core.Tray;

/// <summary>
/// The tray's files: only their paths are kept (settings key <see cref="Key"/>), never the
/// files themselves. At most 20, each once (paths compare without case, as Windows does);
/// new ones go at the end and the oldest drop off the front, as on the Mac.
/// </summary>
public static class TrayList
{
    public const int MaxItems = 20;
    public const string Key = "tray.items";

    /// <summary>The list with new paths added; blank and relative paths are left out.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string> items, IEnumerable<string> paths)
    {
        var next = items.ToList();
        foreach (var path in paths)
        {
            if (IsUsable(path) && !next.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                next.Add(path);
            }
        }
        return next.Count > MaxItems ? next.Skip(next.Count - MaxItems).ToList() : next;
    }

    public static IReadOnlyList<string> Remove(IReadOnlyList<string> items, string path) =>
        items.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// Drops the paths a check found missing. Paths added after the check started weren't
    /// checked and stay.
    /// </summary>
    public static IReadOnlyList<string> WithoutMissing(IReadOnlyList<string> items, IReadOnlyCollection<string> missing) =>
        items.Where(p => !missing.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>A full path with no line breaks in it.</summary>
    public static bool IsUsable(string path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && !path.Any(char.IsControl);

    /// <summary>A file's name shortened in the middle, so its start and its extension both show.</summary>
    public static string MiddleEllipsis(string name, int maxLength)
    {
        if (name.Length <= maxLength || maxLength < 3)
        {
            return name;
        }
        var tail = (maxLength - 1) / 2;
        var head = maxLength - 1 - tail;
        var start = name[..head];
        var end = name[^tail..];
        if (char.IsHighSurrogate(start[^1]))
        {
            start = start[..^1];
        }
        if (char.IsLowSurrogate(end[0]))
        {
            end = end[1..];
        }
        return start + "…" + end;
    }

    /// <summary>The name shown for a path: the file or folder name, or the drive for a drive.</summary>
    public static string DisplayName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed;
    }
}
