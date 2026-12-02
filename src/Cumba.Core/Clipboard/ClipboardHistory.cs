using System.Globalization;

namespace Cumba.Core.Clipboard;

/// <summary>One copied thing in the history, with when it was copied.</summary>
public sealed class ClipItem(ClipContent content, DateTimeOffset date)
{
    public Guid Id { get; } = Guid.NewGuid();

    public ClipContent Content { get; } = content;

    public DateTimeOffset Date { get; } = date;

    /// <summary>The full size of an image or screenshot, once read.</summary>
    public (int Width, int Height)? PixelSize { get; internal set; }

    /// <summary>The app it was copied from, as the key of its icon; in memory only, like the item.</summary>
    public string? App { get; set; }
}

/// <summary>Units for "5m ago", numbered as ICU's relative date-time units.</summary>
public enum RelativeUnit
{
    Year = 0,
    Month = 2,
    Week = 3,
    Day = 4,
    Hour = 5,
    Minute = 6,
    Second = 7,
}

/// <summary>
/// What was copied lately, newest first, in memory only: the Mac's rules. A copy made again
/// moves to the top, the history keeps 20 items, and images together stay under 120 MB
/// (the oldest go first).
/// </summary>
public sealed class ClipboardHistory
{
    public const int MaxEntries = 20;
    public const long MaxImageBytes = 120_000_000;

    /// <summary>
    /// Windows puts a screenshot on the clipboard just before it saves the file, so a
    /// screenshot that comes this soon after an image takes that image's place.
    /// </summary>
    public static readonly TimeSpan ScreenshotMergeWindow = TimeSpan.FromSeconds(10);

    private readonly List<ClipItem> items = [];

    public IReadOnlyList<ClipItem> Items => items;

    /// <summary>The item Cumba put back on the clipboard last, until something new is copied.</summary>
    public Guid? LastCopiedId { get; private set; }

    /// <summary>Adds something at the top, without duplicates and within the limits.</summary>
    public ClipItem Record(ClipContent content, DateTimeOffset now)
    {
        items.RemoveAll(i => i.Content.Equals(content));
        var item = new ClipItem(content, now);
        items.Insert(0, item);
        if (items.Count > MaxEntries)
        {
            items.RemoveRange(MaxEntries, items.Count - MaxEntries);
        }
        var imageBytes = items.Sum(i => i.Content.ImageBytes);
        while (imageBytes > MaxImageBytes)
        {
            var oldest = items.FindLastIndex(i => i.Content.ImageBytes > 0);
            if (oldest < 0)
            {
                break;
            }
            imageBytes -= items[oldest].Content.ImageBytes;
            items.RemoveAt(oldest);
        }
        LastCopiedId = null;
        return item;
    }

    /// <summary>A new screenshot file: replaces the image copied for it a moment ago, if there is one.</summary>
    public ClipItem RecordScreenshot(string path, DateTimeOffset now)
    {
        if (items.Count > 0 && items[0].Content.Kind == ClipKind.Image && now - items[0].Date <= ScreenshotMergeWindow)
        {
            items.RemoveAt(0);
        }
        return Record(ClipContent.Screenshot(path), now);
    }

    /// <summary>Cumba put this item back on the clipboard: it moves to the top and shows as copied.</summary>
    public void MarkCopied(Guid id)
    {
        var index = items.FindIndex(i => i.Id == id);
        if (index < 0)
        {
            return;
        }
        var item = items[index];
        items.RemoveAt(index);
        items.Insert(0, item);
        LastCopiedId = id;
    }

    public bool Remove(Guid id)
    {
        if (LastCopiedId == id)
        {
            LastCopiedId = null;
        }
        return items.RemoveAll(i => i.Id == id) > 0;
    }

    public void Clear()
    {
        items.Clear();
        LastCopiedId = null;
    }

    public ClipItem? Find(Guid id) => items.Find(i => i.Id == id);

    public void SetPixelSize(Guid id, int width, int height)
    {
        if (Find(id) is { } item)
        {
            item.PixelSize = (width, height);
        }
    }
}

/// <summary>
/// A card's top line: the kind and when it was copied. When the two don't fit on one line the
/// time goes under the kind; the row decides for all its cards, so they stay one height.
/// </summary>
public static class ClipCardLayout
{
    /// <summary>Card widths beside other widgets and alone in a tab.</summary>
    public const double CompactWidth = 118;
    public const double DetailedWidth = 150;

    /// <summary>Narrow cards leave the kind to the symbol and the color, so the time fits.</summary>
    public static bool ShowsTitle(double width) => width >= 140;

    /// <summary>Whether the kind and the time fit side by side; the widths are the texts' own.</summary>
    public static bool FitsOnOneLine(double titleWidth, double timeWidth, double width)
    {
        // The padding, the symbol, the gaps around the kind and the least space before the time.
        var room = width - 2 * 8 - 14 - 3 * 5 - 2;
        return titleWidth + timeWidth <= room;
    }

    /// <summary>Whether any card of the row needs its time under the kind.</summary>
    public static bool StacksTime(IEnumerable<(double Title, double Time)> widths, double width) =>
        ShowsTitle(width) && widths.Any(w => !FitsOnOneLine(w.Title, w.Time, width));

    /// <summary>
    /// When it was copied: the time of day, or the day for older items. (The Mac says "26m
    /// ago"; Windows has no approved strings for that, and a clock time needs no ticking.)
    /// </summary>
    /// <summary>
    /// How long ago, in the largest whole unit, as the Mac's relative format picks it: under a
    /// minute in seconds (0 reads "now"), then minutes, hours, days, weeks, months, years.
    /// The value is negative, for the past.
    /// </summary>
    public static (int Value, RelativeUnit Unit) Relative(DateTimeOffset date, DateTimeOffset now)
    {
        var ago = now - date;
        if (ago < TimeSpan.Zero)
        {
            ago = TimeSpan.Zero;
        }
        var (value, unit) = ago switch
        {
            { TotalSeconds: < 60 } => ((int)ago.TotalSeconds, RelativeUnit.Second),
            { TotalMinutes: < 60 } => ((int)ago.TotalMinutes, RelativeUnit.Minute),
            { TotalHours: < 24 } => ((int)ago.TotalHours, RelativeUnit.Hour),
            { TotalDays: < 7 } => ((int)ago.TotalDays, RelativeUnit.Day),
            { TotalDays: < 30 } => ((int)(ago.TotalDays / 7), RelativeUnit.Week),
            { TotalDays: < 365 } => ((int)(ago.TotalDays / 30), RelativeUnit.Month),
            _ => ((int)(ago.TotalDays / 365), RelativeUnit.Year),
        };
        return (-value, unit);
    }

    /// <summary>The clock time today, else the date: used when the relative words can't be had.</summary>
    public static string Time(DateTimeOffset date, DateTimeOffset now, CultureInfo culture)
    {
        var local = date.ToLocalTime();
        return local.Date == now.ToLocalTime().Date
            ? local.ToString("t", culture)
            : local.ToString("M", culture);
    }
}
