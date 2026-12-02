using System.Globalization;
using Cumba.Core.Clipboard;

namespace Cumba.Core.Tests;

public static class ClipboardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 14, 5, 0, TimeSpan.Zero);

    private static ClipContent Text(string value) => ClipContent.FromText(value)!;

    [Test]
    public static void SaysHowLongAgoInTheLargestWholeUnit()
    {
        Expect.Equal((0, RelativeUnit.Second), ClipCardLayout.Relative(T0, T0));
        Expect.Equal((-59, RelativeUnit.Second), ClipCardLayout.Relative(T0, T0.AddSeconds(59.9)));
        Expect.Equal((-1, RelativeUnit.Minute), ClipCardLayout.Relative(T0, T0.AddSeconds(60)));
        Expect.Equal((-26, RelativeUnit.Minute), ClipCardLayout.Relative(T0, T0.AddMinutes(26.5)));
        Expect.Equal((-23, RelativeUnit.Hour), ClipCardLayout.Relative(T0, T0.AddHours(23.9)));
        Expect.Equal((-1, RelativeUnit.Day), ClipCardLayout.Relative(T0, T0.AddHours(24)));
        Expect.Equal((-2, RelativeUnit.Week), ClipCardLayout.Relative(T0, T0.AddDays(15)));
        Expect.Equal((-3, RelativeUnit.Month), ClipCardLayout.Relative(T0, T0.AddDays(95)));
        Expect.Equal((-1, RelativeUnit.Year), ClipCardLayout.Relative(T0, T0.AddDays(400)));
        // A clock set back doesn't make it "in 5 minutes".
        Expect.Equal((0, RelativeUnit.Second), ClipCardLayout.Relative(T0, T0.AddMinutes(-5)));
    }

    [Test]
    public static void KeepsNewestFirstWithoutDuplicates()
    {
        var history = new ClipboardHistory();
        history.Record(Text("one"), T0);
        history.Record(Text("two"), T0.AddSeconds(1));
        history.Record(Text("one"), T0.AddSeconds(2));
        Expect.SequenceEqual(["t:one", "t:two"], history.Items.Select(i => i.Content.Key));
        Expect.Equal(T0.AddSeconds(2), history.Items[0].Date);
    }

    [Test]
    public static void StaysWithinTheLimits()
    {
        var history = new ClipboardHistory();
        for (var i = 0; i < ClipboardHistory.MaxEntries + 5; i++)
        {
            history.Record(Text($"item {i}"), T0.AddSeconds(i));
        }
        Expect.Equal(ClipboardHistory.MaxEntries, history.Items.Count);
        Expect.Equal("item 24", history.Items[0].Content.Text);
        var longText = ClipContent.FromText(new string('x', ClipContent.MaxTextLength + 10))!;
        Expect.Equal(ClipContent.MaxTextLength, longText.Text!.Length);
        // A surrogate pair at the cut isn't split.
        var emoji = new string('x', ClipContent.MaxTextLength - 1) + "😀";
        Expect.Equal(ClipContent.MaxTextLength - 1, ClipContent.FromText(emoji)!.Text!.Length);
    }

    [Test]
    public static void ImagesStayUnderTheirMemoryBudgetOldestFirst()
    {
        var history = new ClipboardHistory();
        var images = Enumerable.Range(0, 6).Select(i => ClipContent.FromImage(Bytes(24_000_000, (byte)i))!).ToList();
        history.Record(Text("text"), T0);
        foreach (var image in images)
        {
            history.Record(image, T0);
        }
        Expect.True(history.Items.Sum(i => i.Content.ImageBytes) <= ClipboardHistory.MaxImageBytes);
        Expect.Equal(images[5], history.Items[0].Content);
        Expect.False(history.Items.Any(i => i.Content.Equals(images[0])));
        Expect.True(history.Items.Any(i => i.Content.Kind == ClipKind.Text));
        Expect.Equal<ClipContent?>(null, ClipContent.FromImage(Bytes(ClipContent.MaxImageBytes + 1, 1)));
        Expect.Equal<ClipContent?>(null, ClipContent.FromImage([]));
    }

    [Test]
    public static void TheSameImageCopiedAgainMovesUp()
    {
        var history = new ClipboardHistory();
        history.Record(ClipContent.FromImage(Bytes(100, 7))!, T0);
        history.Record(Text("between"), T0);
        history.Record(ClipContent.FromImage(Bytes(100, 7))!, T0);
        Expect.Equal(2, history.Items.Count);
        Expect.Equal(ClipKind.Image, history.Items[0].Content.Kind);
    }

    [Test]
    public static void SingleWebAddressesAreLinks()
    {
        var link = ClipContent.FromText("  https://example.com/a?b=1 \n")!;
        Expect.Equal(ClipKind.Link, link.Kind);
        Expect.Equal("https://example.com/a?b=1", link.Text);
        Expect.Equal("example.com", link.LinkHost);
        Expect.Equal(ClipKind.Text, ClipContent.FromText("see https://example.com")!.Kind);
        Expect.Equal(ClipKind.Text, ClipContent.FromText("file:///C:/Windows/win.ini")!.Kind);
        Expect.Equal(ClipKind.Text, ClipContent.FromText("ftp://example.com")!.Kind);
        Expect.Equal<ClipContent?>(null, ClipContent.FromText("   \r\n"));
    }

    [Test]
    public static void FilesCompareWithoutCaseAndEmptyListsAreNothing()
    {
        var a = ClipContent.FromFiles([@"C:\Users\me\Report.pdf"])!;
        var b = ClipContent.FromFiles([@"c:\users\me\report.PDF"])!;
        Expect.True(a.Equals(b));
        Expect.False(a.Equals(ClipContent.Screenshot(@"C:\Users\me\Report.pdf")));
        Expect.Equal<ClipContent?>(null, ClipContent.FromFiles(["", " "]));
    }

    [Test]
    public static void AScreenshotTakesThePlaceOfTheImageCopiedForIt()
    {
        var history = new ClipboardHistory();
        history.Record(Text("before"), T0);
        history.Record(ClipContent.FromImage(Bytes(10, 1))!, T0.AddSeconds(1));
        history.RecordScreenshot(@"C:\Users\me\Pictures\Screenshots\Shot 1.png", T0.AddSeconds(2));
        Expect.SequenceEqual([ClipKind.Screenshot, ClipKind.Text], history.Items.Select(i => i.Content.Kind));
        // Long after an image, a screenshot is its own item.
        history.Record(ClipContent.FromImage(Bytes(10, 2))!, T0.AddSeconds(3));
        history.RecordScreenshot(@"C:\Users\me\Pictures\Screenshots\Shot 2.png", T0.AddSeconds(30));
        Expect.SequenceEqual([ClipKind.Screenshot, ClipKind.Image, ClipKind.Screenshot, ClipKind.Text], history.Items.Select(i => i.Content.Kind));
    }

    [Test]
    public static void CopyingBackMovesUpAndMarksTheItemUntilTheNextCopy()
    {
        var history = new ClipboardHistory();
        var first = history.Record(Text("one"), T0);
        history.Record(Text("two"), T0);
        history.MarkCopied(first.Id);
        Expect.Equal(first.Id, history.Items[0].Id);
        Expect.Equal<Guid?>(first.Id, history.LastCopiedId);
        history.Record(Text("three"), T0);
        Expect.Equal<Guid?>(null, history.LastCopiedId);
        Expect.True(history.Remove(first.Id));
        Expect.False(history.Remove(first.Id));
        history.SetPixelSize(history.Items[0].Id, 4, 3);
        Expect.Equal<(int, int)?>((4, 3), history.Items[0].PixelSize);
        history.Clear();
        Expect.Equal(0, history.Items.Count);
    }

    [Test]
    public static void CardTimesGoUnderKindsTooLongForOneLine()
    {
        // Widths as the Mac measures them at 10 and 9 points.
        Expect.True(ClipCardLayout.FitsOnOneLine(22, 34, ClipCardLayout.DetailedWidth));
        Expect.False(ClipCardLayout.FitsOnOneLine(95, 26, ClipCardLayout.DetailedWidth));
        Expect.True(ClipCardLayout.StacksTime([(22, 34), (95, 26)], ClipCardLayout.DetailedWidth));
        Expect.False(ClipCardLayout.StacksTime([(22, 34)], ClipCardLayout.DetailedWidth));
        // Narrow cards show no kind, so their time always fits.
        Expect.False(ClipCardLayout.ShowsTitle(ClipCardLayout.CompactWidth));
        Expect.False(ClipCardLayout.StacksTime([(95, 26)], ClipCardLayout.CompactWidth));
    }

    [Test]
    public static void CardTimesAreTheClockTodayAndTheDayBefore()
    {
        var culture = CultureInfo.GetCultureInfo("tr-TR");
        var now = DateTimeOffset.Now;
        Expect.Equal(now.ToLocalTime().ToString("t", culture), ClipCardLayout.Time(now, now, culture));
        var older = now.AddDays(-2);
        Expect.Equal(older.ToLocalTime().ToString("M", culture), ClipCardLayout.Time(older, now, culture));
    }

    private static byte[] Bytes(int length, byte fill)
    {
        var bytes = new byte[length];
        Array.Fill(bytes, fill);
        return bytes;
    }
}
