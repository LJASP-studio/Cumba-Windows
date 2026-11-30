using System.Security.Cryptography;

namespace Cumba.Core.Clipboard;

/// <summary>What kind of thing was copied; the card's label, color and symbol follow it.</summary>
public enum ClipKind
{
    Text,
    Link,
    Image,
    Files,
    /// <summary>A screenshot Windows just saved; only its location is kept.</summary>
    Screenshot,
}

/// <summary>
/// One copied thing: text, a link, an image (PNG bytes), files or a new screenshot. Two
/// contents are the same when their <see cref="Key"/> is, so a copy made again moves up
/// instead of showing twice (the Mac's rule).
/// </summary>
public sealed class ClipContent : IEquatable<ClipContent>
{
    /// <summary>Longer text is cut, as on the Mac.</summary>
    public const int MaxTextLength = 5_000;

    /// <summary>Larger images are skipped, so the history stays light in memory.</summary>
    public const int MaxImageBytes = 25_000_000;

    private ClipContent(ClipKind kind, string? text, IReadOnlyList<string> paths, byte[]? image, string key)
    {
        Kind = kind;
        Text = text;
        Paths = paths;
        ImageData = image;
        Key = key;
    }

    public ClipKind Kind { get; }

    /// <summary>The text, or the link's address.</summary>
    public string? Text { get; }

    /// <summary>The files, or the screenshot's file.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>The image as PNG.</summary>
    public byte[]? ImageData { get; }

    public long ImageBytes => ImageData?.LongLength ?? 0;

    /// <summary>What makes two contents the same.</summary>
    public string Key { get; }

    /// <summary>The link's host, for its card.</summary>
    public string? LinkHost => Kind == ClipKind.Link && Uri.TryCreate(Text, UriKind.Absolute, out var uri) ? uri.Host : null;

    /// <summary>Text, or a link when it's a single web address; null for blank text.</summary>
    public static ClipContent? FromText(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }
        if (IsWebAddress(trimmed))
        {
            return new ClipContent(ClipKind.Link, trimmed, [], null, "l:" + trimmed);
        }
        var cut = Cut(trimmed, MaxTextLength);
        return new ClipContent(ClipKind.Text, cut, [], null, "t:" + cut);
    }

    /// <summary>Files and folders by their full paths; null when there are none.</summary>
    public static ClipContent? FromFiles(IEnumerable<string> paths)
    {
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0)
        {
            return null;
        }
        return new ClipContent(ClipKind.Files, null, list, null, "f:" + string.Join("\n", list.Select(p => p.ToLowerInvariant())));
    }

    /// <summary>An image as PNG; null when empty or too large. Hashes the bytes, so call it off the UI thread.</summary>
    public static ClipContent? FromImage(byte[] png)
    {
        if (png.Length == 0 || png.Length > MaxImageBytes)
        {
            return null;
        }
        return new ClipContent(ClipKind.Image, null, [], png, "i:" + Convert.ToHexString(SHA256.HashData(png)));
    }

    public static ClipContent Screenshot(string path) =>
        new(ClipKind.Screenshot, null, [path], null, "s:" + path.ToLowerInvariant());

    /// <summary>A single http or https address with a host, and nothing else.</summary>
    public static bool IsWebAddress(string text) =>
        !text.Any(char.IsWhiteSpace)
        && Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0;

    /// <summary>The first characters of a text, never splitting a surrogate pair.</summary>
    public static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }
        var end = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
        return text[..end];
    }

    public bool Equals(ClipContent? other) => other is not null && Key == other.Key;

    public override bool Equals(object? obj) => Equals(obj as ClipContent);

    public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => Key.Length > 40 ? Key[..40] : Key;
}
