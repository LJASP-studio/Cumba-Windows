using System.Runtime.InteropServices;
using System.Text;
using Cumba.Core.Agents;
using Cumba.Shell;

namespace Cumba.Agents;

/// <summary>What installing or removing would change in one agent's file.</summary>
internal sealed record HookPlan(AgentKind Agent, string Path, string Before, string After, List<TextDiff.Line> Diff);

/// <summary>
/// Reads and writes the agents' own settings files: <c>%USERPROFILE%\.claude\settings.json</c>
/// and <c>%USERPROFILE%\.codex\hooks.json</c> (or <c>%CODEX_HOME%\hooks.json</c>). A change is
/// shown first, then written only after the user agrees: the old file is copied next to it as
/// <c>&lt;name&gt;.bak-YYYYMMDD-HHMMSS</c> and the new one replaces it in one step.
/// All of it runs off the UI thread.
/// </summary>
internal static class HookFiles
{
    public static string FilePath(AgentKind agent)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (agent == AgentKind.Codex)
        {
            var codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            return System.IO.Path.Combine(string.IsNullOrWhiteSpace(codexHome) ? System.IO.Path.Combine(home, ".codex") : codexHome, "hooks.json");
        }
        return System.IO.Path.Combine(home, ".claude", "settings.json");
    }

    /// <summary>
    /// This copy's Cumba.exe, as the hooks name it. Codex gets the 8.3 short path when the real
    /// one has spaces, so its command line works in cmd and PowerShell alike.
    /// </summary>
    public static string ExePath(AgentKind agent)
    {
        var path = Environment.ProcessPath ?? System.IO.Path.Combine(AppContext.BaseDirectory, "Cumba.exe");
        if (agent == AgentKind.Codex && path.Contains(' '))
        {
            var buffer = new StringBuilder(1024);
            var length = GetShortPathNameW(path, buffer, buffer.Capacity);
            if (length > 0 && length < buffer.Capacity && !buffer.ToString().Contains(' '))
            {
                return buffer.ToString();
            }
        }
        return path;
    }

    public static Task<HookStatus?> StatusAsync(AgentKind agent) => Task.Run(() =>
    {
        try
        {
            var text = File.Exists(FilePath(agent)) ? File.ReadAllText(FilePath(agent)) : null;
            return HookConfig.Parse(text) is { } settings ? HookConfig.Status(settings, agent, ExePath(agent)) : (HookStatus?)null;
        }
        catch (Exception e)
        {
            Log.Write($"{agent.Key()} hooks unreadable: {e.GetType().Name}");
            return null;
        }
    });

    /// <summary>What installing (or removing) would do; null when the file can't be read as JSON.</summary>
    public static Task<HookPlan?> PlanAsync(AgentKind agent, bool install) => Task.Run(() =>
    {
        var path = FilePath(agent);
        var before = File.Exists(path) ? File.ReadAllText(path) : "";
        if (HookConfig.Parse(before) is not { } settings)
        {
            return null;
        }
        var next = install ? HookConfig.Installing(settings, agent, ExePath(agent)) : HookConfig.Removing(settings, agent);
        var after = HookConfig.Render(next);
        var shown = before.Length == 0 ? "" : HookConfig.Render(settings);
        return new HookPlan(agent, path, before, after, TextDiff.Lines(shown, after));
    });

    /// <summary>Writes a plan if the file is still as it was when the plan was made.</summary>
    public static Task<bool> ApplyAsync(HookPlan plan) => Task.Run(() =>
    {
        try
        {
            var now = File.Exists(plan.Path) ? File.ReadAllText(plan.Path) : "";
            if (now != plan.Before)
            {
                return false;
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(plan.Path)!);
            if (File.Exists(plan.Path))
            {
                File.Copy(plan.Path, $"{plan.Path}.bak-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: false);
            }
            var temp = plan.Path + ".cumba-tmp";
            File.WriteAllText(temp, plan.After, new UTF8Encoding(false));
            File.Move(temp, plan.Path, overwrite: true);
            Log.Write($"{plan.Agent.Key()} hooks written");
            return true;
        }
        catch (Exception e)
        {
            Log.Write($"{plan.Agent.Key()} hooks not written: {e.GetType().Name}");
            return false;
        }
    });

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetShortPathNameW(string longPath, StringBuilder shortPath, int length);
}
