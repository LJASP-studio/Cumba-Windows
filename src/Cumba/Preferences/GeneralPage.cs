using System.Diagnostics;
using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>Pause and quit, and the app's version and its own use of the processor and memory.</summary>
internal sealed class GeneralPage(AppModel model, Action quit, PageInfo info) : SettingsPage(model, info)
{
    private DispatcherQueueTimer? timer;
    private TextBlock? usage;
    private TimeSpan lastCpu;
    private long lastTicks;

    protected override ModelChange Watches => ModelChange.Paused;

    protected override void Build(StackPanel column)
    {
        var pause = SettingsUi.Toggle(Model.Settings.IsPaused,
            on => Edit(() => Model.Update(s => s with { IsPaused = on }, ModelChange.Paused)));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Pause"), pause)));

        column.Children.Add(SettingsUi.Section(L("About")));
        var version = typeof(GeneralPage).Assembly.GetName().Version ?? new Version(0, 1, 0);
        usage = new TextBlock { Style = SettingsUi.Style("CumbaSecondary"), FontSize = 14 };
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Version"), new TextBlock
            {
                Text = $"{version.Major}.{version.Minor}.{version.Build}",
                Style = SettingsUi.Style("CumbaSecondary"),
                FontSize = 14,
                IsTextSelectionEnabled = true,
            }),
            SettingsUi.Card(L("Resource use"), usage)));
        ShowUsage(cpu: null);

        // Last and on its own, as on the Mac: "Quit Cumba" with a "Quit" button.
        var quitButton = new Button { Content = L("Quit") };
        quitButton.Click += (_, _) => quit();
        var last = SettingsUi.Stack(SettingsUi.Card(L("Quit Cumba"), quitButton));
        last.Margin = new Microsoft.UI.Xaml.Thickness(0, 28, 0, 0);
        column.Children.Add(last);
    }

    public override void OnShown()
    {
        lastCpu = Process.GetCurrentProcess().TotalProcessorTime;
        lastTicks = Stopwatch.GetTimestamp();
        timer ??= DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(2);
        timer.Tick -= OnTick;
        timer.Tick += OnTick;
        timer.Start();
    }

    public override void OnHidden() => timer?.Stop();

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var ticks = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(lastTicks, ticks).TotalSeconds;
        // Of the whole processor, as Task Manager shows it.
        var share = elapsed > 0 ? (cpu - lastCpu).TotalSeconds / elapsed / Environment.ProcessorCount : 0;
        lastCpu = cpu;
        lastTicks = ticks;
        ShowUsage(Math.Max(0, share));
    }

    private void ShowUsage(double? cpu)
    {
        if (usage is null)
        {
            return;
        }
        var culture = Model.Strings.Culture;
        var memory = SettingsUi.Number(PrivateWorkingSet() / 1048576.0, 1, culture) + " MB";
        usage.Text = cpu is { } share
            ? Model.Strings.Format("CPU %@ · Memory %@", share.ToString("P1", culture), memory)
            : Model.Strings.Format("Memory %@", memory);
    }

    /// <summary>The memory only this process uses, the number Task Manager shows.</summary>
    private static long PrivateWorkingSet()
    {
        var counters = new Native.PROCESS_MEMORY_COUNTERS_EX2 { cb = (uint)Marshal.SizeOf<Native.PROCESS_MEMORY_COUNTERS_EX2>() };
        return Native.GetProcessMemoryInfo(Native.GetCurrentProcess(), ref counters, counters.cb)
            ? (long)counters.PrivateWorkingSetSize
            : Process.GetCurrentProcess().WorkingSet64;
    }
}
