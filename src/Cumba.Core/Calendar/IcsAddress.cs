namespace Cumba.Core.Ics;

/// <summary>
/// The secret address of a published calendar, as pasted: Outlook.com's ICS link or
/// Google Calendar's secret iCal address. Only https (webcal:// is the same address), so the
/// secret never travels in the clear.
/// </summary>
public static class IcsAddress
{
    /// <summary>Longer than this isn't a calendar address (and wouldn't fit Windows' credential store).</summary>
    public const int MaxLength = 2000;

    /// <summary>The address to fetch, or null when the text isn't an https or webcal address.</summary>
    public static Uri? Normalize(string? text)
    {
        var trimmed = text?.Trim().Trim('"', '\'', '<', '>');
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || trimmed.Any(char.IsWhiteSpace))
        {
            return null;
        }
        if (trimmed.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed[(trimmed.IndexOf("://", StringComparison.Ordinal) + 3)..];
        }
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(uri.Host)
            || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }
        return uri;
    }

    /// <summary>A feed starts with BEGIN:VCALENDAR (after a byte order mark or blank lines).</summary>
    public static bool LooksLikeCalendar(string text) =>
        text.AsSpan().TrimStart(['﻿', ' ', '\t', '\r', '\n']).StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase);
}
