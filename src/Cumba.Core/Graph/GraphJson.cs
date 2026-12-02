using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Graph;

/// <summary>A Microsoft Graph error: its code (e.g. "ErrorAccessDenied", OneNote's "20266") and HTTP status.</summary>
public sealed class GraphException(int status, string? code, TimeSpan? retryAfter = null)
    : Exception($"Graph {status} {code}")
{
    public int Status { get; } = status;

    public string? Code { get; } = code;

    /// <summary>How long Graph asked to wait (429 or 503 with Retry-After).</summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;

    /// <summary>The sign-in has to be renewed: an expired or revoked token.</summary>
    public bool NeedsSignIn => Status == 401;

    /// <summary>Graph is busy and asked to come back later.</summary>
    public bool IsThrottled => Status is 429 or 503 or 504;
}

/// <summary>Reading Graph's JSON: collections with their next page, dates, and errors.</summary>
public static class GraphJson
{
    /// <summary>A collection's items and the link to its next page, if any.</summary>
    public static (IReadOnlyList<JsonElement> Items, Uri? Next) Page(JsonElement root)
    {
        var items = root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(e => e.Clone()).ToList()
            : [];
        return (items, NextLink(root));
    }

    /// <summary>@odata.nextLink, only when it's Graph's own https address.</summary>
    public static Uri? NextLink(JsonElement root) =>
        String(root, "@odata.nextLink") is { } link && Uri.TryCreate(link, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Equals(GraphUrls.Host, StringComparison.OrdinalIgnoreCase)
            ? uri
            : null;

    public static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static bool Bool(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    public static JsonElement? Object(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    /// <summary>An ISO 8601 instant ("2026-12-02T09:30:00Z").</summary>
    public static DateTimeOffset? Instant(JsonElement element, string name) =>
        String(element, name) is { } text
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? instant
            : null;

    /// <summary>A dateTimeTimeZone's wall clock ("2026-12-02T10:00:00.0000000"), without its zone.</summary>
    public static DateTime? Wall(JsonElement? dateTimeZone) =>
        dateTimeZone is { } value && String(value, "dateTime") is { } text
            && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var wall)
            ? DateTime.SpecifyKind(wall, DateTimeKind.Unspecified)
            : null;

    /// <summary>Graph's error body, {"error":{"code":"…","message":"…"}}, as an exception.</summary>
    public static GraphException Error(int status, string? body, TimeSpan? retryAfter = null)
    {
        string? code = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(body))
            {
                using var document = JsonDocument.Parse(body);
                code = Object(document.RootElement, "error") is { } error ? String(error, "code") : null;
            }
        }
        catch (JsonException)
        {
        }
        return new GraphException(status, code, retryAfter);
    }
}

/// <summary>Graph's addresses; every request goes to this one host.</summary>
public static class GraphUrls
{
    public const string Host = "graph.microsoft.com";
    public const string Root = "https://graph.microsoft.com/v1.0";

    /// <summary>A relative path ("/me/calendars") on Graph's v1.0 root.</summary>
    public static Uri For(string path) => new(Root + path);
}
