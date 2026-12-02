using System.Diagnostics;
using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// Pause, starting with Windows, the app's version and its own use of the processor and
/// memory, diagnostics for a bug report, and quit. The Mac's update check isn't here: the
/// Store will update the Windows version.
/// </summary>
internal sealed class GeneralPage(AppModel model, Action quit, Action sayHello, PageInfo info) : SettingsPage(model, info)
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

        column.Children.Add(SettingsUi.Section(L("Startup")));
        var login = SettingsUi.Toggle(LaunchAtLogin.IsOn, on => _ = LaunchAtLogin.SetAsync(on));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Launch at login"), login, L("win-launch-at-login-help"))));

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
            SettingsUi.Card(L("Resource use"), usage),
            SettingsUi.Card(L("Hello animation"), PlayButton(), L("The notch writes hello, as it does the first time Cumba starts.")),
            DiagnosticsCard()));
        ShowUsage(cpu: null);

        // Last and on its own, as on the Mac: "Quit Cumba" with a "Quit" button.
        var quitButton = new Button { Content = L("Quit") };
        quitButton.Click += (_, _) => quit();
        var last = SettingsUi.Stack(SettingsUi.Card(L("Quit Cumba"), quitButton));
        last.Margin = new Microsoft.UI.Xaml.Thickness(0, 28, 0, 0);
        column.Children.Add(last);
    }

    /// <summary>The Mac's Play: the notch writes hello again (not while it's paused or hidden).</summary>
    private Button PlayButton()
    {
        var play = new Button { Content = L("Play") };
        play.Click += (_, _) => sayHello();
        return play;
    }

    /// <summary>The Mac's row: Copy Diagnostics, and once copied, that nothing personal is in it.</summary>
    private Border DiagnosticsCard()
    {
        var copied = SettingsUi.Secondary("");
        copied.FontSize = 14;
        copied.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button { Content = L("Copy Diagnostics"), HorizontalAlignment = HorizontalAlignment.Right };
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            await Diagnostics.CopyAsync(Model);
            copied.Text = L("Copied. It contains no personal data.");
            button.IsEnabled = true;
        };
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(copied);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        return new Border { Style = SettingsUi.Style("CumbaCard"), Child = grid, Tag = L("Copy Diagnostics") };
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
