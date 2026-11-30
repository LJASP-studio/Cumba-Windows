namespace Cumba.Core.SystemStats;

/// <summary>
/// Windows' processor counters since start-up (GetSystemTimes, 100 ns units over every
/// processor). Kernel time includes the idle time.
/// </summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User)
{
    public ulong Total => Kernel + User;
}

/// <summary>Physical memory in use and in all, in bytes.</summary>
public readonly record struct MemoryUse(ulong Used, ulong Total)
{
    public double Fraction => Total > 0 ? Math.Clamp((double)Used / Total, 0, 1) : 0;

    /// <summary>Task Manager's "in use": all physical memory less what is available (GlobalMemoryStatusEx).</summary>
    public static MemoryUse FromStatus(ulong total, ulong available) => new(total - Math.Min(available, total), total);
}

/// <summary>The Mac's System widget rules: CPU load between two readings, sampled once a second while shown.</summary>
public static class SystemLoad
{
    /// <summary>Seconds of CPU history in the graph.</summary>
    public const int HistoryLength = 30;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Share of time the processors were busy between two readings, 0 to 1.</summary>
    public static double CpuLoad(CpuTimes old, CpuTimes now)
    {
        if (now.Total <= old.Total || now.Idle < old.Idle)
        {
            return 0;
        }
        var total = (double)(now.Total - old.Total);
        var idle = (double)(now.Idle - old.Idle);
        return Math.Clamp((total - idle) / total, 0, 1);
    }
}

/// <summary>The last loads, oldest first, at most <see cref="Capacity"/> of them.</summary>
public sealed class LoadHistory(int capacity = SystemLoad.HistoryLength)
{
    private readonly List<double> values = [];

    public int Capacity { get; } = capacity;

    public IReadOnlyList<double> Values => values;

    public double? Last => values.Count > 0 ? values[^1] : null;

    public void Add(double load)
    {
        values.Add(Math.Clamp(load, 0, 1));
        if (values.Count > Capacity)
        {
            values.RemoveRange(0, values.Count - Capacity);
        }
    }
}

/// <summary>The Mac's load graph: a line over a filled area, newest on the right, full height at 100%.</summary>
public static class LoadGraph
{
    /// <summary>The line's points for a graph of this size; y grows downwards.</summary>
    public static IReadOnlyList<(double X, double Y)> Line(IReadOnlyList<double> values, int capacity, double width, double height)
    {
        var step = width / Math.Max(capacity - 1, 1);
        var offset = (capacity - values.Count) * step;
        var points = new List<(double X, double Y)>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            points.Add((offset + i * step, height * (1 - Math.Clamp(values[i], 0, 1))));
        }
        return points;
    }

    /// <summary>The area under the line: the line with both ends taken down to the bottom.</summary>
    public static IReadOnlyList<(double X, double Y)> Area(IReadOnlyList<(double X, double Y)> line, double height)
    {
        if (line.Count == 0)
        {
            return [];
        }
        return [(line[0].X, height), .. line, (line[^1].X, height)];
    }
}
