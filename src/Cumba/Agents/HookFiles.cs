using System.Runtime.InteropServices;
using System.Text;
using Cumba.Core.Agents;
using Cumba.Shell;

namespace Cumba.Agents;

/// <summary>What installing or removing would change in one agent's file.</summary>
/// <param name="Before">The file exactly as it was; saving fails if it changed since.</param>
/// <param name="Shown">The old content in the standard format the file is written in.</param>
/// <param name="Diff">The changed lines with two lines around each.</param>
internal sealed record HookPlan(AgentKind Agent, string Path, string Before, string Shown, string After, List<TextDiff.Line> Diff)
{
    public bool HasChanges => Shown != After;

    /// <summary>Saving also changes the file's formatting or key order, which the diff doesn't show line by line.</summary>
    public bool Reformats => HasChanges && Before.Length > 0 && Before.Trim() != Shown.Trim();
}

/// <summary>The hooks in one agent's file: null status when the file isn't plain JSON.</summary>
internal readonly record struct HookFileState(HookStatus? Status, bool Disabled);

/// <summary>
/// Reads and writes the agents' own settings files: <c>%USERPROFILE%\.claude\settings.json</c>
/// and <c>%USERPROFILE%\.codex\hooks.json</c> (or <c>%CODEX_HOME%\hooks.json</c>). A change is
/// shown first, then written only after the user agrees: the old file is copied next to it as
/// <c>&lt;name&gt;.bak-YYYYMMDD-HHMMSS</c> and the new one replaces it in one step. A file that
/// is a symbolic link (a dotfiles setup) is read and written where the link points, so the
/// link stays. All of it runs off the UI thread.
/// </summary>
internal static class HookFiles
{
    public static string FilePath(AgentKind agent)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (agent == AgentKind.Codex)
        {
            return System.IO.Path.Combine(CodexHome.Current, "hooks.json");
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

    public static Task<HookStatus?> StatusAsync(AgentKind agent) => StateAsync(agent).ContinueWith(t => t.Result.Status, TaskScheduler.Default);

    public static Task<HookFileState> StateAsync(AgentKind agent) => Task.Run(() =>
    {
        try
        {
            var path = Target(FilePath(agent));
            var text = File.Exists(path) ? File.ReadAllText(path) : null;
            return HookConfig.Parse(text) is { } settings
                ? new HookFileState(HookConfig.Status(settings, agent, ExePath(agent)), HookConfig.HooksDisabled(settings))
                : new HookFileState(null, false);
        }
        catch (Exception e)
        {
            Log.Write($"{agent.Key()} hooks unreadable: {e.GetType().Name}");
            return new HookFileState(null, false);
        }
    });

    /// <summary>What installing (or removing) would do; null when the file can't be read as JSON.</summary>
    public static Task<HookPlan?> PlanAsync(AgentKind agent, bool install) => Task.Run(() =>
        Plan(agent, settings => install ? HookConfig.Installing(settings, agent, ExePath(agent)) : HookConfig.Removing(settings, agent)));

    /// <summary>The status line bridge in Claude Code's file (its command, like Codex's, has no spaces).</summary>
    public static Task<HookStatus?> StatusLineStatusAsync() => Task.Run(() =>
    {
        try
        {
            var path = Target(FilePath(AgentKind.Claude));
            return HookConfig.Parse(File.Exists(path) ? File.ReadAllText(path) : null) is { } settings
                ? StatusLine.Status(settings, ExePath(AgentKind.Codex))
                : (HookStatus?)null;
        }
        catch (Exception e)
        {
            Log.Write($"status line unreadable: {e.GetType().Name}");
            return null;
        }
    });

    public static Task<HookPlan?> PlanStatusLineAsync(bool install) => Task.Run(() =>
        Plan(AgentKind.Claude, settings => install ? StatusLine.Installing(settings, ExePath(AgentKind.Codex)) : StatusLine.Removing(settings)));

    private static HookPlan? Plan(AgentKind agent, Func<System.Text.Json.Nodes.JsonObject, System.Text.Json.Nodes.JsonObject> change)
    {
        var path = Target(FilePath(agent));
        var before = File.Exists(path) ? File.ReadAllText(path) : "";
        if (HookConfig.Parse(before) is not { } settings)
        {
            return null;
        }
        var after = HookConfig.Render(change(settings));
        var shown = before.Length == 0 ? "" : HookConfig.Render(settings);
        return new HookPlan(agent, path, before, shown, after, TextDiff.Around(TextDiff.Lines(shown, after)));
    }

    /// <summary>Where a symbolic link points (to the end of a chain of them); the path itself otherwise.</summary>
    private static string Target(string path)
    {
        try
        {
            return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }

    /// <summary>
    /// Writes a plan if the file is still as it was when the plan was made. Returns the backup's
    /// file name (or "" when there was no file to back up), or null when the file changed since.
    /// </summary>
    public static Task<string?> ApplyAsync(HookPlan plan) => Task.Run(() =>
    {
        var now = File.Exists(plan.Path) ? File.ReadAllText(plan.Path) : "";
        if (now != plan.Before)
        {
            return null;
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(plan.Path)!);
        var backup = "";
        if (File.Exists(plan.Path))
        {
            var folder = System.IO.Path.GetDirectoryName(plan.Path)!;
            var name = HookConfig.BackupName(System.IO.Path.GetFileName(plan.Path), DateTime.Now, n => File.Exists(System.IO.Path.Combine(folder, n)));
            backup = System.IO.Path.Combine(folder, name);
            File.Copy(plan.Path, backup, overwrite: false);
        }
        var temp = plan.Path + ".cumba-tmp";
        File.WriteAllText(temp, plan.After, new UTF8Encoding(false));
        File.Move(temp, plan.Path, overwrite: true);
        Log.Write($"{plan.Agent.Key()} hooks written");
        return System.IO.Path.GetFileName(backup);
    });

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetShortPathNameW(string longPath, StringBuilder shortPath, int length);
}
