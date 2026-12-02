using System.Net;
using System.Text;
using System.Text.Json;

namespace Cumba.Core.Graph;

/// <summary>A OneNote page as the Notes widget lists it.</summary>
/// <param name="ClientUrl">Opens the page in the OneNote app.</param>
/// <param name="WebUrl">Opens it in the browser when the app isn't there.</param>
public sealed record NotePage(string Id, string Title, DateTimeOffset Modified, Uri? ClientUrl, Uri? WebUrl);

/// <summary>
/// OneNote through Graph (Notes.Read and Notes.Create), the Windows side of the Mac's Notes
/// widget: the last changed pages with a preview, and new pages in the default section.
/// Cumba never changes a page that's there; Notes.Create doesn't even allow it.
/// </summary>
public static class GraphNotes
{
    /// <summary>Pages the widget lists at most, as on the Mac.</summary>
    public const int Shown = 6;

    public const string PagesPath = "/me/onenote/pages?$top=6&$select=id,title,lastModifiedDateTime,links&$orderby=lastModifiedDateTime%20desc";

    /// <summary>New pages go to the default notebook's default section, as the Mac's go to the default folder.</summary>
    public const string NewPagePath = "/me/onenote/pages";

    /// <summary>
    /// OneNote's answers when the account has too many sections or notebooks for the
    /// pages list; the widget then shows nothing rather than a wrong list.
    /// </summary>
    public static readonly IReadOnlySet<string> TooManyCodes = new HashSet<string> { "20266", "10008" };

    public static string PreviewPath(string pageId) => $"/me/onenote/pages/{Uri.EscapeDataString(pageId)}/preview";

    public static IReadOnlyList<NotePage> Pages(JsonElement root) =>
        GraphJson.Page(root).Items
            .Select(p => GraphJson.String(p, "id") is { Length: > 0 } id
                ? new NotePage(id, Ics.IcsCalendar.Clean(GraphJson.String(p, "title"), 200, keepLines: false) ?? "",
                    GraphJson.Instant(p, "lastModifiedDateTime") ?? DateTimeOffset.MinValue,
                    Link(p, "oneNoteClientUrl", "onenote"), Link(p, "oneNoteWebUrl", Uri.UriSchemeHttps))
                : null)
            .OfType<NotePage>()
            .OrderByDescending(p => p.Modified)
            .Take(Shown)
            .ToList();

    /// <summary>A page's preview text: Graph's complete phrases, up to 300 characters.</summary>
    public static string? Preview(JsonElement root) =>
        Ics.IcsCalendar.Clean(GraphJson.String(root, "previewText"), 300, keepLines: false);

    /// <summary>
    /// A new page's HTML: the first line is its title, as the Mac's "The first line becomes
    /// the title"; every other line a paragraph. Everything is escaped, so text stays text.
    /// </summary>
    public static string NewPageHtml(string text, DateTimeOffset created)
    {
        var lines = Lines(text);
        var title = lines[0].Trim();
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html><head><title>").Append(WebUtility.HtmlEncode(title)).Append("</title>");
        html.Append("<meta name=\"created\" content=\"").Append(created.ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture)).Append("\" />");
        html.Append("</head><body>");
        foreach (var line in lines.Skip(1))
        {
            html.Append("<p>").Append(WebUtility.HtmlEncode(line)).Append("</p>");
        }
        html.Append("</body></html>");
        return html.ToString();
    }

    /// <summary>A link of the page's "links" object, only with the expected scheme.</summary>
    private static Uri? Link(JsonElement page, string name, string scheme) =>
        GraphJson.Object(page, "links") is { } links && GraphJson.Object(links, name) is { } link
            && GraphJson.String(link, "href") is { } href && Uri.TryCreate(href, UriKind.Absolute, out var uri)
            && uri.Scheme.Equals(scheme, StringComparison.OrdinalIgnoreCase)
            ? uri
            : null;

    /// <summary>A note's lines, whichever line breaks it has (Windows' text box writes a lone \r).</summary>
    public static string[] Lines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
}
