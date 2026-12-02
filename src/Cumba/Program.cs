using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Cumba;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Claude Code and Codex run "Cumba.exe --hook <agent>" for each event: no window, no WinUI.
        if (args is ["--hook", var agent, ..])
        {
            return Agents.HookClient.Run(agent);
        }
        // A script's activity beside the notch (Settings > Connections > Scripts): no window.
        if (args is ["--activity", .. var activity])
        {
            return Scripts.ActivityClient.Run(activity);
        }
        // Claude Code's status line, once the bridge is installed: no window either.
        if (args is ["--status-line", ..])
        {
            return Agents.StatusLineClient.Run(args);
        }
        if (args.Length == 0 && Agents.HookClient.IsBareHookCall())
        {
            return 0;
        }
        var options = LaunchOptions.Parse(args);
        AppPaths.UseDataFolder(options.DataFolder);
        using var instance = SingleInstance.TryClaim();
        if (instance is null)
        {
            SingleInstance.SignalRunningCopy();
            return 0;
        }
        Log.Start();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(start =>
        {
            try
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            }
            catch (Exception e)
            {
                StartFailure.Show(e);
            }
        });
        Log.Finish();
        return 0;
    }
}
