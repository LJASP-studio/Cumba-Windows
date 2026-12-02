using System.Text.Json.Nodes;
using Cumba.Core.Agents;

namespace Cumba.Core.Tests;

public static class StatusLineTests
{
    private const string Exe = @"C:\Users\me\Tools\Cumba\Cumba.exe";

    [Test]
    public static void InstallingWrapsTheUsersCommandAndKeepsTheLinesOtherKeys()
    {
        var settings = HookConfig.Parse("""{ "statusLine": { "type": "command", "command": "~/.claude/line.sh \"a b\"", "padding": 2 } }""")!;
        var installed = StatusLine.Installing(settings, Exe);
        var command = (string)installed["statusLine"]!["command"]!;
        Expect.True(command.StartsWith("C:/Users/me/Tools/Cumba/Cumba.exe --status-line --then ", StringComparison.Ordinal), command);
        Expect.False(command.Contains('"') || command.Contains('\\'), command);
        Expect.Equal(2, (int)installed["statusLine"]!["padding"]!);
        Expect.Equal(HookStatus.Installed, StatusLine.Status(installed, Exe));
        Expect.Equal("~/.claude/line.sh \"a b\"", StatusLine.Inside(command).Previous);
        // Installing again keeps the user's command, not a second copy of Cumba's.
        Expect.Equal(command, (string)StatusLine.Installing(installed, Exe)["statusLine"]!["command"]!);
        // Another folder: out of date, and updating keeps the user's command.
        Expect.Equal(HookStatus.Outdated, StatusLine.Status(installed, @"D:\Cumba\Cumba.exe"));
        var removed = StatusLine.Removing(installed);
        Expect.Equal("~/.claude/line.sh \"a b\"", (string)removed["statusLine"]!["command"]!);
        Expect.Equal(2, (int)removed["statusLine"]!["padding"]!);
    }

    [Test]
    public static void WithoutAStatusLineRemovingTakesItAway()
    {
        var installed = StatusLine.Installing([], Exe);
        Expect.Equal("C:/Users/me/Tools/Cumba/Cumba.exe --status-line", (string)installed["statusLine"]!["command"]!);
        Expect.Equal(null, StatusLine.Removing(installed)["statusLine"]);
        Expect.Equal(HookStatus.NotInstalled, StatusLine.Status([], Exe));
        // Someone else's command that happens to mention Cumba is left alone.
        Expect.False(StatusLine.Inside("echo Cumba.exe --status-line; rm -rf x").IsOurs);
        Expect.False(StatusLine.Inside("C:/Cumba/Cumba.exe --status-line --then !!").IsOurs);
    }

    [Test]
    public static void TheInputGivesTheContextAndBothLimits()
    {
        var input = StatusLine.Parse("""
            {"session_id":"s1","context_window":{"used_percentage":42.5},
             "rate_limits":{"five_hour":{"used_percentage":34,"resets_at":1800000000},"seven_day":{"used_percentage":12}}}
            """)!;
        Expect.Equal("s1", input.SessionId);
        Expect.Near(0.425, input.ContextFraction ?? 0);
        Expect.Equal(2, input.Limits.Count);
        Expect.Equal<int?>(300, input.Limits[0].WindowMinutes);
        Expect.Equal<DateTimeOffset?>(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), input.Limits[0].ResetsAt);
        Expect.Equal<int?>(10080, input.Limits[1].WindowMinutes);
        // Early in a session the percentage is null, and API keys get no limits.
        var early = StatusLine.Parse("""{"session_id":"s2","context_window":{"used_percentage":null}}""")!;
        Expect.Equal<double?>(null, early.ContextFraction);
        Expect.Equal(0, early.Limits.Count);
        Expect.Equal(null, StatusLine.Parse("""{"context_window":{}}"""));
        Expect.Equal(null, StatusLine.Parse("not json"));
    }

    [Test]
    public static void AnExactNumberIsNotReplacedByTheEstimate()
    {
        var store = new AgentSessionStore();
        var payload = HookPayload.Decode("""{"session_id":"s","hook_event_name":"UserPromptSubmit","cwd":"C:\\p"}""")!;
        store.Update("s", payload, SessionState.Working, "p", DateTimeOffset.Now);
        Expect.False(store.Find("s")!.HasStatusLine);
        Expect.True(store.SetUsage("s", 0.4, [], fromStatusLine: true));
        Expect.True(store.Find("s")!.HasStatusLine);
        Expect.Near(0.4, store.Find("s")!.ContextFraction ?? 0);
    }
}
