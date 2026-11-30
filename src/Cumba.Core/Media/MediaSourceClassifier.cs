namespace Cumba.Core.Media;

/// <summary>
/// Tells Spotify, browsers and other apps apart by the app id Windows reports for a player
/// and the app's name. Both are split into words, so "Arc" doesn't match "Archive".
/// </summary>
public static class MediaSourceClassifier
{
    private static readonly HashSet<string> BrowserWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "msedge", "edge", "chrome", "chromium", "firefox", "brave", "opera", "vivaldi", "arc",
        "zen", "waterfox", "librewolf", "floorp", "thorium", "yandex", "whale", "browser",
        // Firefox's app id on Windows is a hash of its install folder; this is the default one.
        "308046b0af4a39cb",
    };

    public static MediaSource Classify(string appId, string? appName = null)
    {
        var words = Words(appId).Concat(Words(appName)).ToList();
        if (words.Any(w => w.Equals("spotify", StringComparison.OrdinalIgnoreCase)
            || w.StartsWith("spotifyab", StringComparison.OrdinalIgnoreCase)))
        {
            return MediaSource.Spotify;
        }
        return words.Any(BrowserWords.Contains) ? MediaSource.Browser : MediaSource.OtherApp;
    }

    private static IEnumerable<string> Words(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (letter && start < 0)
            {
                start = i;
            }
            else if (!letter && start >= 0)
            {
                var word = text[start..i];
                // "chrome.exe" and "Chrome.ABC123" (a profile) both count as Chrome.
                yield return word;
                start = -1;
            }
        }
    }
}
