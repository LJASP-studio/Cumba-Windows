using System.Text.Json.Nodes;

namespace Cumba.Core.Shortcuts;

/// <summary>
/// The Shortcuts widget's favorites on Windows, which has no Shortcuts app: up to six apps,
/// files, folders, web addresses or Power Automate flows the user picked. Each is kept as its
/// full path, its address or its Start menu app ID (settings key <see cref="Key"/>) and opened
/// by the shell, never through a command line.
/// </summary>
public static class ShortcutFavorites
{
    public const int MaxFavorites = 6;
    public const string Key = "shortcuts.favorites";
    /// <summary>The names of picked Start menu apps, whose IDs don't say them.</summary>
    public const string NamesKey = "shortcuts.names";
    /// <summary>A Start menu app: this, then the app's ID in the system's Apps folder.</summary>
    public const string AppPrefix = @"shell:AppsFolder\";
    private const string FlowScheme = "ms-powerautomate";
    private const string FlowPath = "/console/flow/run";

    /// <summary>File types that open an app: their name is shown without the extension.</summary>
    private static readonly string[] AppExtensions = [".lnk", ".exe", ".url", ".appref-ms"];

    /// <summary>A full local path, an http or https address with a host, a flow or a Start menu app; nothing else runs.</summary>
    public static bool IsRunnable(string target) => IsWebAddress(target) || IsPath(target) || IsFlow(target) || IsApp(target);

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

    /// <summary>
    /// A Power Automate for desktop flow's run address, as its properties give it:
    /// ms-powerautomate:/console/flow/run with a workflowName, or a workflowId for work accounts.
    /// </summary>
    public static bool IsFlow(string target) =>
        !string.IsNullOrEmpty(target)
        && !target.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && Uri.TryCreate(target, UriKind.Absolute, out var uri)
        && string.Equals(uri.Scheme, FlowScheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.AbsolutePath.TrimEnd('/'), FlowPath, StringComparison.OrdinalIgnoreCase)
        && Query(uri).Keys.Any(k => k.Equals("workflowName", StringComparison.OrdinalIgnoreCase) || k.Equals("workflowId", StringComparison.OrdinalIgnoreCase));

    /// <summary>An app from the Start menu's list: its ID after <see cref="AppPrefix"/>.</summary>
    public static bool IsApp(string target) =>
        target.StartsWith(AppPrefix, StringComparison.OrdinalIgnoreCase)
        && target.Length > AppPrefix.Length
        && target.Length <= 1024
        && !target.Any(c => char.IsControl(c) || c == '"');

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
    /// What was typed as a web address, as an https address ("example.com" works too), or a
    /// flow's run address; null when it's neither.
    /// </summary>
    public static string? WebAddress(string typed)
    {
        var text = typed.Trim();
        if (text.StartsWith(FlowScheme + ":", StringComparison.OrdinalIgnoreCase))
        {
            // A flow named with spaces may come pasted with them unescaped.
            var flow = text.Replace(" ", "%20", StringComparison.Ordinal);
            return IsFlow(flow) ? flow : null;
        }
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

    /// <summary>
    /// The button's text: a site's host, a flow's or an app's name, or a file or folder name.
    /// </summary>
    /// <param name="names">The picked apps' names (<see cref="ReadNames"/>).</param>
    public static string DisplayName(string target, IReadOnlyDictionary<string, string>? names = null)
    {
        if (IsWebAddress(target) && Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            var host = uri.Host;
            return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
        }
        if (IsFlow(target) && Uri.TryCreate(target, UriKind.Absolute, out var flow))
        {
            var query = Query(flow);
            var key = query.Keys.FirstOrDefault(k => k.Equals("workflowName", StringComparison.OrdinalIgnoreCase));
            return key is not null && query[key].Trim().Length > 0 ? query[key].Trim() : "Power Automate";
        }
        if (IsApp(target))
        {
            if (names is not null && names.TryGetValue(target, out var appName) && appName.Trim().Length > 0)
            {
                return appName.Trim();
            }
            // Without its name: a path's file name ("notepad"), or the ID itself.
            var id = target[AppPrefix.Length..];
            return id.Contains('\\') && Path.GetFileNameWithoutExtension(id.TrimEnd('\\')) is { Length: > 0 } file ? file : id;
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

    /// <summary>The picked apps' names from settings, by favorite.</summary>
    public static IReadOnlyDictionary<string, string> ReadNames(JsonNode? node)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node is JsonObject saved)
        {
            foreach (var (target, value) in saved)
            {
                if (IsApp(target) && value is JsonValue v && v.TryGetValue<string>(out var name))
                {
                    names[target] = name;
                }
            }
        }
        return names;
    }

    /// <summary>The names to save: only those of the favorites that are apps.</summary>
    public static JsonObject WriteNames(IReadOnlyList<string> favorites, IReadOnlyDictionary<string, string> names)
    {
        var saved = new JsonObject();
        foreach (var target in favorites.Where(IsApp))
        {
            if (names.TryGetValue(target, out var name))
            {
                saved[target] = name;
            }
        }
        return saved;
    }

    /// <summary>An address's query, each value unescaped; the first of a repeated key wins.</summary>
    private static Dictionary<string, string> Query(Uri uri)
    {
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = pair.IndexOf('=');
            var key = Uri.UnescapeDataString(split < 0 ? pair : pair[..split]);
            var value = split < 0 ? "" : Uri.UnescapeDataString(pair[(split + 1)..]);
            query.TryAdd(key, value);
        }
        return query;
    }
}
