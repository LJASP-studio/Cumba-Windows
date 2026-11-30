using System.Text.RegularExpressions;

namespace Cumba.Core.Ics;

/// <summary>
/// Finds a video call link in an event for the Join button, by the Mac's rule: only https
/// links to known meeting services count, so a random link in the notes isn't offered.
/// </summary>
public static partial class MeetingLink
{
    public static readonly IReadOnlyList<string> Hosts =
    [
        "zoom.us", "meet.google.com", "teams.microsoft.com", "teams.live.com", "webex.com",
        "facetime.apple.com", "whereby.com", "meet.jit.si",
    ];

    /// <summary>Join appears from this long before the start until the end.</summary>
    public static readonly TimeSpan JoinLead = TimeSpan.FromMinutes(15);

    /// <summary>The first meeting link among the event's own links, then in its texts (location, notes).</summary>
    public static Uri? Find(IEnumerable<string?> links, IEnumerable<string?> texts)
    {
        foreach (var link in links)
        {
            if (Meeting(link?.Trim()) is { } uri)
            {
                return uri;
            }
        }
        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }
            foreach (Match match in Links().Matches(text))
            {
                if (Meeting(match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '\'', '"')) is { } uri)
                {
                    return uri;
                }
            }
        }
        return null;
    }

    public static bool IsMeeting(Uri uri) =>
        uri.IsAbsoluteUri
        && uri.Scheme == Uri.UriSchemeHttps
        && Hosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether Join shows now: from <see cref="JoinLead"/> before the start until the end.</summary>
    public static bool CanJoin(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now) =>
        start - JoinLead <= now && end > now;

    private static Uri? Meeting(string? text) =>
        text is { Length: > 0 and < 2048 } && Uri.TryCreate(text, UriKind.Absolute, out var uri) && IsMeeting(uri) ? uri : null;

    [GeneratedRegex(@"https?://[^\s<>""'`]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Links();
}
