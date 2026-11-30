using System.Globalization;
using System.Text;

namespace Cumba.Core.Agents;

/// <summary>
/// Text measured in what people see as characters (grapheme clusters), as the Mac counts
/// them, so an emoji or a letter with its accent is never cut in half.
/// </summary>
public static class Graphemes
{
    public static int Count(string text)
    {
        var count = 0;
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            rest = rest[StringInfo.GetNextTextElementLength(rest)..];
            count++;
        }
        return count;
    }

    /// <summary>The first <paramref name="count"/> characters.</summary>
    public static string Prefix(string text, int count) => text[..PrefixLength(text, count)];

    /// <summary>Where the first <paramref name="count"/> characters end, in UTF-16 units.</summary>
    public static int PrefixLength(string text, int count)
    {
        var length = 0;
        var span = text.AsSpan();
        for (var i = 0; i < count && length < span.Length; i++)
        {
            length += StringInfo.GetNextTextElementLength(span[length..]);
        }
        return length;
    }

    /// <summary>At most <paramref name="length"/> UTF-16 units, never ending inside a surrogate pair.</summary>
    public static string Capped(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }
        var end = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
        return text[..end];
    }

    public static bool IsLetterOrNumber(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune);
}
