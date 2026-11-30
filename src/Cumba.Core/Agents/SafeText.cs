using System.Globalization;
using System.Text;

namespace Cumba.Core.Agents;

/// <summary>
/// Text from a hook made safe to show next to an Allow button, by the Mac's rules. Nothing
/// that could hide part of a command survives silently: control, bidi and zero-width
/// characters are shown as ⟨U+XXXX⟩, long runs of spaces or blank lines and stacked
/// combining marks are collapsed, and the length is capped. When anything like that happened,
/// <see cref="IsSuspicious"/> is true and the notch offers only Deny and In Terminal.
/// </summary>
public readonly record struct SafeText
{
    /// <summary>Longest text shown, in Unicode scalars.</summary>
    public const int MaxScalars = 4000;
    /// <summary>Runs of spaces longer than this are collapsed and flagged.</summary>
    public const int MaxSpaceRun = 12;
    /// <summary>Line breaks in a row (two blank lines); more could push the rest of a command out of the card's box.</summary>
    public const int MaxLineBreaks = 3;
    /// <summary>Combining marks allowed on one base character.</summary>
    public const int MaxCombiningMarks = 3;

    public string Text { get; }
    public bool IsSuspicious { get; }

    public SafeText(string raw)
    {
        var output = new StringBuilder(Math.Min(raw.Length, MaxScalars * 2) + 16);
        var suspicious = false;
        var spaceRun = 0;
        var lineBreaks = 0;
        var combining = 0;
        var count = 0;

        void FlushLineBreaks()
        {
            if (lineBreaks == 0)
            {
                return;
            }
            if (lineBreaks > MaxLineBreaks)
            {
                output.Append(CultureInfo.InvariantCulture, $"\n⟨{lineBreaks} line breaks⟩\n");
                suspicious = true;
            }
            else
            {
                output.Append('\n', lineBreaks);
            }
            lineBreaks = 0;
        }

        void FlushSpaces()
        {
            if (spaceRun == 0)
            {
                return;
            }
            if (spaceRun > MaxSpaceRun)
            {
                output.Append(CultureInfo.InvariantCulture, $"⟨{spaceRun} spaces⟩");
                suspicious = true;
            }
            else
            {
                output.Append(' ', spaceRun);
            }
            spaceRun = 0;
        }

        var index = 0;
        while (index < raw.Length)
        {
            // A lone surrogate isn't a character at all; it's shown by its code and flagged.
            var status = Rune.DecodeFromUtf16(raw.AsSpan(index), out var rune, out var used);
            var isBroken = status != System.Buffers.OperationStatus.Done;
            var value = isBroken ? raw[index] : rune.Value;
            index += Math.Max(1, used);
            count++;
            if (count > MaxScalars)
            {
                suspicious = true;
                break;
            }
            if (value == ' ')
            {
                spaceRun++;
                continue;
            }
            if (value == '\n')
            {
                // Spaces on an otherwise blank line belong to the run of line breaks.
                if (lineBreaks > 0)
                {
                    spaceRun = 0;
                }
                FlushSpaces();
                lineBreaks++;
                continue;
            }
            FlushLineBreaks();
            FlushSpaces();
            var category = isBroken ? UnicodeCategory.Surrogate : Rune.GetUnicodeCategory(rune);
            switch (category)
            {
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.EnclosingMark:
                    combining++;
                    if (combining > MaxCombiningMarks)
                    {
                        suspicious = true;
                        continue;
                    }
                    output.Append(rune.ToString());
                    continue;
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.OtherNotAssigned:
                case UnicodeCategory.Surrogate:
                    if (value == '\t')
                    {
                        output.Append('⇥');
                    }
                    else
                    {
                        output.Append(Escaped(value));
                        suspicious = true;
                    }
                    break;
                default:
                    output.Append(rune.ToString());
                    break;
            }
            combining = 0;
        }
        // Trailing line breaks hide nothing.
        lineBreaks = Math.Min(lineBreaks, MaxLineBreaks);
        FlushLineBreaks();
        FlushSpaces();
        if (count > MaxScalars)
        {
            output.Append("\n⟨…⟩");
        }
        Text = output.ToString();
        IsSuspicious = suspicious;
    }

    public static string Escaped(int scalar) => "⟨U+" + scalar.ToString("X4", CultureInfo.InvariantCulture) + "⟩";
}
