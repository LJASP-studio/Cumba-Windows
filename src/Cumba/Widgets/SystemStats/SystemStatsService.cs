using Cumba.Core.SystemStats;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// CPU and memory for the System widgets: read once a second on a thread-pool thread, and
/// only while one of them is on screen (Windows has no change event for these). The CPU
/// history stays between openings, as on the Mac, so every System widget shows the same graph.
/// </summary>
internal sealed class SystemStatsService(DispatcherQueue queue)
{
    private readonly HashSet<object> watchers = [];
    private readonly LoadHistory history = new();
    private System.Threading.Timer? timer;
    private CpuTimes? previous;
    /// <summary>Counts sampling runs, so a reading from a stopped one is dropped.</summary>
    private int run;

    /// <summary>Raised on the UI thread after each reading.</summary>
    public event Action? Changed;

    /// <summary>CPU loads, oldest first, 0 to 1.</summary>
    public IReadOnlyList<double> Cpu => history.Values;

    public int Capacity => history.Capacity;

    public MemoryUse? Memory { get; private set; }

    /// <summary>A view went on or off screen; readings run while any view is on.</summary>
    public void Watch(object watcher, bool on)
    {
        if (on ? !watchers.Add(watcher) : !watchers.Remove(watcher))
        {
            return;
        }
        if (on && watchers.Count == 1)
        {
            Begin();
        }
        else if (!on && watchers.Count == 0)
        {
            End();
        }
    }

    private void Begin()
    {
        var current = ++run;
        previous = null;
        // The first reading at once, for memory and the CPU's starting point; then once a second.
        timer = new System.Threading.Timer(_ => Sample(current), null, TimeSpan.Zero, SystemLoad.Interval);
    }

    private void End()
    {
        run++;
        timer?.Dispose();
        timer = null;
    }

    /// <summary>On a thread-pool thread: read both counters, then hand them to the UI thread.</summary>
    private void Sample(int current)
    {
        CpuTimes? cpu;
        MemoryUse? memory;
        try
        {
            cpu = SystemStatsNative.ReadCpu();
            memory = SystemStatsNative.ReadMemory();
        }
        catch (Exception e)
        {
            Log.Write($"system stats failed: {e.GetType().Name} {e.Message}");
            return;
        }
        queue.Post("system stats", () => Record(current, cpu, memory));
    }

    private void Record(int current, CpuTimes? cpu, MemoryUse? memory)
    {
        if (current != run)
        {
            return;
        }
        if (previous is { } old && cpu is { } now)
        {
            history.Add(SystemLoad.CpuLoad(old, now));
        }
        previous = cpu ?? previous;
        Memory = memory ?? Memory;
        Changed?.Invoke();
    }
}
