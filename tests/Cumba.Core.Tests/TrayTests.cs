using Cumba.Core.Tray;

namespace Cumba.Core.Tests;

public static class TrayTests
{
    [Test]
    public static void KeepsFullPathsOnceAndDropsTheRest()
    {
        var list = TrayList.Add([], [@"C:\a\report.pdf", @"c:\A\Report.PDF", "", "relative.txt", "https://example.com", @"D:\photos"]);
        Expect.SequenceEqual([@"C:\a\report.pdf", @"D:\photos"], list);
        Expect.SequenceEqual([@"D:\photos"], TrayList.Remove(list, @"c:\a\REPORT.pdf"));
    }

    [Test]
    public static void HoldsTwentyAndTheOldestGoFirst()
    {
        var list = TrayList.Add([], Enumerable.Range(0, 25).Select(i => $@"C:\f\{i}.txt"));
        Expect.Equal(TrayList.MaxItems, list.Count);
        Expect.Equal(@"C:\f\5.txt", list[0]);
        Expect.Equal(@"C:\f\24.txt", list[^1]);
    }

    [Test]
    public static void MissingFilesGoButOnesAddedSinceTheCheckStay()
    {
        var list = TrayList.WithoutMissing([@"C:\a.txt", @"C:\b.txt", @"C:\new.txt"], [@"c:\B.txt"]);
        Expect.SequenceEqual([@"C:\a.txt", @"C:\new.txt"], list);
    }

    [Test]
    public static void LongNamesAreShortenedInTheMiddle()
    {
        Expect.Equal("short.txt", TrayList.MiddleEllipsis("short.txt", 11));
        Expect.Equal("Quart…t.pdf", TrayList.MiddleEllipsis("Quarterly report.pdf", 11));
        Expect.Equal(11, TrayList.MiddleEllipsis("Quarterly report.pdf", 11).Length);
        Expect.Equal("report.pdf", TrayList.DisplayName(@"C:\docs\report.pdf"));
        Expect.Equal("docs", TrayList.DisplayName(@"C:\docs\"));
        Expect.Equal("C:", TrayList.DisplayName(@"C:\"));
    }
}
