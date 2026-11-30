using Cumba.Core.SystemStats;

namespace Cumba.Core.Tests;

public static class SystemStatsTests
{
    [Test]
    public static void LoadIsTheBusyShareOfTheInterval()
    {
        // Kernel time includes idle time: 100 busy kernel + 850 idle, then 120 + 870.
        var old = new CpuTimes(Idle: 850, Kernel: 900, User: 100);
        var now = new CpuTimes(Idle: 870, Kernel: 940, User: 160);
        Expect.Near(0.8, SystemLoad.CpuLoad(old, now));
    }

    [Test]
    public static void NoTimePassedMeansZero()
    {
        var times = new CpuTimes(1, 2, 3);
        Expect.Equal(0.0, SystemLoad.CpuLoad(times, times));
        // Counters that went backwards (a reading from another start) are no load either.
        Expect.Equal(0.0, SystemLoad.CpuLoad(new CpuTimes(10, 20, 30), times));
    }

    [Test]
    public static void MemoryInUseIsWhatIsNotAvailable()
    {
        var memory = MemoryUse.FromStatus(total: 16_000, available: 4_000);
        Expect.Equal(12_000UL, memory.Used);
        Expect.Near(0.75, memory.Fraction);
        Expect.Equal(0UL, MemoryUse.FromStatus(total: 8, available: 10).Used);
        Expect.Equal(0.0, new MemoryUse(0, 0).Fraction);
    }

    [Test]
    public static void HistoryKeepsTheLastThirtySeconds()
    {
        var history = new LoadHistory();
        Expect.Equal<double?>(null, history.Last);
        for (var i = 0; i < 40; i++)
        {
            history.Add(i / 100.0);
        }
        Expect.Equal(30, history.Values.Count);
        Expect.Near(0.10, history.Values[0]);
        Expect.Near(0.39, history.Last ?? -1);
        history.Add(3);
        Expect.Near(1, history.Last ?? -1);
    }

    [Test]
    public static void TheGraphGrowsInFromTheRight()
    {
        var line = LoadGraph.Line([0.5, 1, 0], capacity: 5, width: 40, height: 20);
        Expect.SequenceEqual(new[] { (20.0, 10.0), (30.0, 0.0), (40.0, 20.0) }, line);
        var area = LoadGraph.Area(line, 20);
        Expect.SequenceEqual(new[] { (20.0, 20.0), (20.0, 10.0), (30.0, 0.0), (40.0, 20.0), (40.0, 20.0) }, area);
        Expect.Equal(0, LoadGraph.Area([], 20).Count);
    }
}
