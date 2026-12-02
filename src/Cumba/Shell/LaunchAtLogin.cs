using Microsoft.Win32;

namespace Cumba.Shell;

/// <summary>
/// "Launch at login": the documented per-user Run key (HKCU\...\CurrentVersion\Run), which
/// starts Cumba when you sign in to Windows. It shows what Cumba wrote there: Windows offers
/// an app without a package no documented way to read the Startup apps switch in Settings or
/// Task Manager. A Store package will use its StartupTask instead.
/// </summary>
internal static class LaunchAtLogin
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Cumba";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsOn
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(Name) is string;
            }
            catch (Exception e)
            {
                Log.Write($"launch at login unreadable: {e.GetType().Name}");
                return false;
            }
        }
    }

    public static Task SetAsync(bool on) => Task.Run(() =>
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on)
            {
                key.SetValue(Name, Command, RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(Name, throwOnMissingValue: false);
            }
            Log.Write($"launch at login {on}");
        }
        catch (Exception e)
        {
            Log.Write($"launch at login not changed: {e.GetType().Name}");
        }
    });

    /// <summary>
    /// After the folder was moved, the entry points at the Cumba that's running now, so the
    /// next sign-in still finds it.
    /// </summary>
    public static Task RepairAsync() => Task.Run(() =>
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(Name) is string value && !string.Equals(value, Command, StringComparison.OrdinalIgnoreCase))
            {
                key.SetValue(Name, Command, RegistryValueKind.String);
                Log.Write($"launch at login moved to this folder");
            }
        }
        catch (Exception e)
        {
            Log.Write($"launch at login not repaired: {e.GetType().Name}");
        }
    });
}
