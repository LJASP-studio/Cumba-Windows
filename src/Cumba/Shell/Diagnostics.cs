using System.Management;
using System.Runtime.InteropServices;
using Cumba.Agents;
using Cumba.Core.Agents;
using Cumba.Core.Diagnostics;
using Cumba.Core.Notch;
using Cumba.Interop;
using Cumba.Notch;
using Cumba.Preferences;
using Cumba.Widgets;
using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;

namespace Cumba.Shell;

/// <summary>
/// "Copy Diagnostics", as on the Mac: text for a bug report with versions, the computer's
/// model, the displays, the panel's settings, the theme, the widgets in each tab, the agents'
/// hooks and the permissions' states. Never names, paths, tokens or anything a widget shows.
/// </summary>
internal static class Diagnostics
{
    public static async Task CopyAsync(AppModel model)
    {
        var text = await ReportAsync(model);
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    public static async Task<string> ReportAsync(AppModel model)
    {
        // The slow parts off the UI thread: WMI and the agents' settings files.
        var computer = Task.Run(Computer);
        var claude = HookFiles.StatusAsync(AgentKind.Claude);
        var codex = HookFiles.StatusAsync(AgentKind.Codex);

        var settings = model.Settings;
        var version = typeof(Diagnostics).Assembly.GetName().Version ?? new Version(0, 0, 0);
        var lines = new List<string>
        {
            $"Cumba {version.Major}.{version.Minor}.{version.Build}",
            await Task.Run(WindowsVersion),
            $"Model: {await computer}",
        };
        var choice = PanelScreens.Parse(settings.GetText(PanelScreens.Key));
        var notch = Displays.Choose(choice);
        var displays = Displays.All();
        for (var i = 0; i < displays.Count; i++)
        {
            var display = displays[i];
            var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
            Native.GetMonitorInfo(display.Monitor, ref info);
            Native.GetDpiForMonitor(display.Monitor, Native.MDT_EFFECTIVE_DPI, out var dpi, out _);
            lines.Add(DiagnosticsText.Screen(i, new ScreenFacts(info.rcMonitor.Width, info.rcMonitor.Height, dpi,
                display.IsPrimary, display.IsBuiltIn, display.Monitor == notch)));
        }
        lines.Add($"Panel: paused={settings.IsPaused} hover={settings.OpensOnHover} open={DiagnosticsText.Seconds(settings.OpenDelay)} " +
            $"close={DiagnosticsText.Seconds(settings.CloseDelay)} fullScreenHide={settings.HidesInFullScreen} display={PanelScreens.RawValue(choice)} " +
            $"tabs={settings.TabBarStyle}");
        var theme = model.Theme;
        lines.Add($"Theme: {(model.Themes.IsBuiltIn(theme.Id) ? theme.Id : "custom")} ({theme.Material})");
        foreach (var tab in model.Layout.Tabs)
        {
            lines.Add($"Tab: {string.Join(", ", tab.Widgets)}");
        }
        lines.Add($"Language: {model.Strings.Language}");
        lines.Add($"Claude Code hooks: {Describe(await claude)}, Codex hooks: {Describe(await codex)}");
        lines.Add($"Permissions: location={WeatherLocation.Access(model)} camera={(PermissionsPage.CameraAllowed() ? "Allowed" : "NotAllowed")}");
        return string.Join("\n", lines);
    }

    private static string Describe(HookStatus? status) => status?.ToString() ?? "unreadable";

    /// <summary>"Windows 24H2 (10.0.26100.4652) Arm64".</summary>
    private static string WindowsVersion()
    {
        var os = Environment.OSVersion.Version;
        string? display = null;
        object? update = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            display = key?.GetValue("DisplayVersion") as string;
            update = key?.GetValue("UBR");
        }
        catch (Exception e)
        {
            Log.Write($"diagnostics: version unreadable {e.GetType().Name}");
        }
        var build = update is int ubr ? $"{os.Major}.{os.Minor}.{os.Build}.{ubr}" : $"{os.Major}.{os.Minor}.{os.Build}";
        return $"Windows {display ?? "?"} ({build}) {RuntimeInformation.OSArchitecture}";
    }

    /// <summary>The maker and model, as Windows' System Information shows them.</summary>
    private static string Computer()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    return $"{item["Manufacturer"]} {item["Model"]}".Trim();
                }
            }
        }
        catch (Exception e)
        {
            Log.Write($"diagnostics: model unreadable {e.GetType().Name}");
        }
        return "unknown";
    }
}
