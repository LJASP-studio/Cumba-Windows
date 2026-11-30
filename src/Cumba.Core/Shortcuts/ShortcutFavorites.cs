namespace Cumba.Core.Shortcuts;

/// <summary>
/// The Shortcuts widget's favorites on Windows, which has no Shortcuts app: up to six apps,
/// files, folders or web addresses the user picked. Each is kept as its full path or its
/// http(s) address (settings key <see cref="Key"/>) and opened by the shell, never through a
/// command line.
/// </summary>
public static class ShortcutFavorites
{
    public const int MaxFavorites = 6;
    public const string Key = "shortcuts.favorites";

    /// <summary>File types that open an app: their name is shown without the extension.</summary>
    private static readonly string[] AppExtensions = [".lnk", ".exe", ".url", ".appref-ms"];

    /// <summary>A full local path, or an http or https address with a host; nothing else runs.</summary>
    public static bool IsRunnable(string target) => IsWebAddress(target) || IsPath(target);

    public static bool IsWebAddress(string target) =>
        !string.IsNullOrEmpty(target)
        && !target.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && Uri.TryCreate(target, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0;

    public static bool IsPath(string target) =>
        !string.IsNullOrWhiteSpace(target)
        && !target.Any(char.IsControl)
        && !target.Contains("://", StringComparison.Ordinal)
        && Path.IsPathFullyQualified(target);

    /// <summary>The list with one more favorite at the end, unless it's there, full or not runnable.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string> favorites, string target)
    {
        if (!IsRunnable(target) || favorites.Count >= MaxFavorites || favorites.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return favorites;
        }
        return [.. favorites, target];
    }

    public static IReadOnlyList<string> Remove(IReadOnlyList<string> favorites, string target) =>
        favorites.Where(f => !string.Equals(f, target, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The saved favorites that can run, each once, at most six.</summary>
    public static IReadOnlyList<string> Clean(IEnumerable<string> saved)
    {
        var list = new List<string>();
        foreach (var target in saved)
        {
            list = [.. Add(list, target)];
        }
        return list;
    }

    /// <summary>
    /// What was typed as a web address, as an https address ("example.com" works too); null
    /// when it isn't one.
    /// </summary>
    public static string? WebAddress(string typed)
    {
        var text = typed.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
        {
            return null;
        }
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }
        if (!IsWebAddress(text) || !Uri.TryCreate(text, UriKind.Absolute, out var uri) || !uri.Host.Contains('.'))
        {
            return null;
        }
        return uri.AbsoluteUri;
    }

    /// <summary>The button's text: a site's host, an app's name, or a file or folder name.</summary>
    public static string DisplayName(string target)
    {
        if (IsWebAddress(target) && Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            var host = uri.Host;
            return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
        }
        var trimmed = target.TrimEnd('\\', '/');
        var name = Path.GetFileName(trimmed);
        if (name.Length == 0)
        {
            return trimmed;
        }
        var extension = Path.GetExtension(name);
        return AppExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ? name[..^extension.Length] : name;
    }
}
