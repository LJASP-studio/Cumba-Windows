using System.Management;
using Cumba.Shell;

namespace Cumba.Indicators;

/// <summary>
/// The built-in screen's brightness from WMI's brightness event (no administrator rights
/// needed). Desktops and external screens don't report it, and then nothing shows.
/// <see cref="Changed"/> comes on a WMI thread.
/// </summary>
internal sealed class BrightnessMonitor
{
    private ManagementEventWatcher? watcher;
    private Timer? fake;

    /// <summary>The brightness changed, 0 to 1.</summary>
    public event Action<double>? Changed;

    /// <summary>Starts listening; off the UI thread, as WMI takes a moment.</summary>
    public void Start()
    {
        if (LaunchOptions.Current.FakeBrightness)
        {
            var level = 0.3;
            fake = new Timer(_ =>
            {
                level = level < 0.5 ? 0.8 : 0.3;
                Changed?.Invoke(level);
            }, null, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(6));
            return;
        }
        try
        {
            var scope = new ManagementScope(@"root\WMI");
            using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness")))
            using (var screens = searcher.Get())
            {
                if (screens.Count == 0)
                {
                    Log.Write($"brightness: no built-in screen");
                    return;
                }
            }
            watcher = new ManagementEventWatcher(scope, new EventQuery("SELECT Brightness FROM WmiMonitorBrightnessEvent"));
            watcher.EventArrived += (_, e) =>
            {
                if (e.NewEvent["Brightness"] is byte percent)
                {
                    Changed?.Invoke(percent / 100.0);
                }
            };
            watcher.Start();
        }
        catch (ManagementException e)
        {
            // "Not supported" on screens without a brightness control.
            Log.Write($"brightness unavailable: {e.ErrorCode}");
            watcher?.Dispose();
            watcher = null;
        }
    }

    public void Stop()
    {
        fake?.Dispose();
        fake = null;
        try
        {
            watcher?.Stop();
        }
        catch (ManagementException)
        {
        }
        watcher?.Dispose();
        watcher = null;
    }
}
