using System.Text.Json.Nodes;
using Cumba.Core.Agents;

namespace Cumba.Core.Tests;

public static class HookConfigTests
{
    private const string Exe = @"C:\Users\test\Downloads\Cumba\Cumba.exe";

    private const string UserFile = """
        {
          "model": "opus",
          "hooks": {
            "Stop": [
              { "hooks": [ { "type": "command", "command": "notify-send done" } ] }
            ]
          }
        }
        """;

    [Test]
    public static void InstallingAddsEveryEventAndKeepsTheUsersOwnHooks()
    {
        var settings = HookConfig.Parse(UserFile)!;
        var installed = HookConfig.Installing(settings, AgentKind.Claude, Exe);
        Expect.Equal(HookStatus.Installed, HookConfig.Status(installed, AgentKind.Claude, Exe));
        Expect.Equal("opus", (string?)installed["model"]);
        var stop = (JsonArray)installed["hooks"]!["Stop"]!;
        Expect.Equal(2, stop.Count);
        Expect.Equal("notify-send done", (string?)stop[0]!["hooks"]![0]!["command"]);
        var ours = stop[1]!["hooks"]![0]!;
        Expect.Equal(Exe, (string?)ours["command"]);
        Expect.Equal("--hook", (string?)ours["args"]![0]);
        Expect.Equal(300, (int)installed["hooks"]!["PermissionRequest"]![0]!["hooks"]![0]!["timeout"]!);
        Expect.Equal(HookConfig.Events(AgentKind.Claude).Count, ((JsonObject)installed["hooks"]!).Count);
    }

    [Test]
    public static void InstallingTwiceDoesNotDuplicateAndRemovingRestoresTheFile()
    {
        var settings = HookConfig.Parse(UserFile)!;
        var twice = HookConfig.Installing(HookConfig.Installing(settings, AgentKind.Claude, Exe), AgentKind.Claude, Exe);
        Expect.Equal(2, ((JsonArray)twice["hooks"]!["Stop"]!).Count);
        var removed = HookConfig.Removing(twice, AgentKind.Claude);
        Expect.True(JsonNode.DeepEquals(settings, removed));
        Expect.Equal(HookStatus.NotInstalled, HookConfig.Status(removed, AgentKind.Claude, Exe));
    }

    [Test]
    public static void AMovedCopyIsOutdatedAndUpdatingReplacesTheOldPath()
    {
        var old = HookConfig.Installing([], AgentKind.Claude, @"D:\Old\Cumba.exe");
        Expect.Equal(HookStatus.Outdated, HookConfig.Status(old, AgentKind.Claude, Exe));
        var updated = HookConfig.Installing(old, AgentKind.Claude, Exe);
        Expect.Equal(HookStatus.Installed, HookConfig.Status(updated, AgentKind.Claude, Exe));
        Expect.False(HookConfig.Render(updated).Contains(@"D:\\Old"));
    }

    [Test]
    public static void RemovingEverythingLeavesNoHooksKey()
    {
        var installed = HookConfig.Installing([], AgentKind.Codex, Exe);
        Expect.Equal(HookStatus.Installed, HookConfig.Status(installed, AgentKind.Codex, Exe));
        Expect.Equal(6, ((JsonObject)installed["hooks"]!).Count);
        Expect.Equal("{}\n", HookConfig.Render(HookConfig.Removing(installed, AgentKind.Codex)));
    }

    [Test]
    public static void CodexCommandsWorkWithoutAShellQuirk()
    {
        Expect.Equal(@"C:\Users\test\Downloads\Cumba\Cumba.exe --hook codex", HookConfig.CodexCommand(Exe));
        Expect.True(HookConfig.IsOurs(new JsonObject { ["command"] = @"C:\PROGRA~1\Cumba\Cumba.exe --hook codex" }, AgentKind.Codex));
        Expect.True(HookConfig.IsOurs(new JsonObject { ["command"] = "\"C:\\a b\\Cumba.exe\" --hook codex" }, AgentKind.Codex));
        Expect.False(HookConfig.IsOurs(new JsonObject { ["command"] = "python hook.py" }, AgentKind.Codex));
        Expect.False(HookConfig.IsOurs(new JsonObject { ["command"] = @"C:\x\NotCumba.exe --hook codex" }, AgentKind.Codex));
        // Claude's and Codex's entries never pass for each other.
        Expect.False(HookConfig.IsOurs(new JsonObject { ["command"] = Exe, ["args"] = new JsonArray("--hook", "claude") }, AgentKind.Codex));
    }

    [Test]
    public static void AFileThatIsNotAnObjectIsLeftAlone()
    {
        Expect.Equal(null, HookConfig.Parse("[1, 2]"));
        Expect.Equal(null, HookConfig.Parse("{ broken"));
        Expect.Equal(0, HookConfig.Parse("")!.Count);
        // Saving would drop comments and trailing commas: such a file isn't touched, as on the Mac.
        Expect.Equal(null, HookConfig.Parse("{ // mine\n \"model\": \"opus\" }"));
        Expect.Equal(null, HookConfig.Parse("{ \"model\": \"opus\", }"));
    }

    [Test]
    public static void DisableAllHooksIsNoticed()
    {
        Expect.True(HookConfig.HooksDisabled(HookConfig.Parse("{ \"disableAllHooks\": true }")!));
        Expect.False(HookConfig.HooksDisabled(HookConfig.Parse("{ \"disableAllHooks\": false }")!));
        Expect.False(HookConfig.HooksDisabled(HookConfig.Parse(UserFile)!));
    }

    [Test]
    public static void TwoBackupsInOneSecondGetTheirOwnNames()
    {
        var now = new DateTime(2026, 12, 2, 14, 5, 9);
        Expect.Equal("settings.json.bak-20261202-140509", HookConfig.BackupName("settings.json", now, _ => false));
        var taken = new HashSet<string> { "settings.json.bak-20261202-140509", "settings.json.bak-20261202-140509-2" };
        Expect.Equal("settings.json.bak-20261202-140509-3", HookConfig.BackupName("settings.json", now, taken.Contains));
    }

    [Test]
    public static void TheDiffShowsOnlyWhatChanged()
    {
        var diff = TextDiff.Lines("a\nb\nc\n", "a\nx\nc\n");
        Expect.Equal(4, diff.Count);
        Expect.Equal(TextDiff.Kind.Same, diff[0].Kind);
        Expect.Equal(new TextDiff.Line(TextDiff.Kind.Removed, "b"), diff[1]);
        Expect.Equal(new TextDiff.Line(TextDiff.Kind.Added, "x"), diff[2]);
        Expect.Equal(3, TextDiff.Lines("", "1\n2\n3").Count(l => l.Kind == TextDiff.Kind.Added));
    }

    [Test]
    public static void TheReviewShowsTwoLinesAroundEachChange()
    {
        var before = string.Join('\n', Enumerable.Range(1, 12).Select(i => $"line {i}"));
        var after = before.Replace("line 2", "line two", StringComparison.Ordinal).Replace("line 11", "line eleven", StringComparison.Ordinal);
        var shown = TextDiff.Around(TextDiff.Lines(before, after));
        Expect.Equal("line 1,line 2,line two,line 3,line 4,…,line 9,line 10,line 11,line eleven,line 12",
            string.Join(",", shown.Select(l => l.Text)));
        Expect.Equal(0, TextDiff.Around(TextDiff.Lines("same", "same")).Count);
    }
}
