using System.Text.Json;
using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Notch;

namespace Cumba.Core.Tests;

/// <summary>The agent texts the tests need, in English, as the app's Strings.json has them once synced.</summary>
internal static class AgentStrings
{
    public static readonly Localizer En = Localizer.Load("""
        {"strings": {
          "%@: %@": {"en": "{0}: {1}"},
          "Claude Code": {"en": "Claude Code"},
          "Thinking…": {"en": "Thinking…"},
          "Running %@": {"en": "Running {0}"},
          "Editing %@": {"en": "Editing {0}"},
          "Reading %@": {"en": "Reading {0}"},
          "Using %@": {"en": "Using {0}"},
          "Searching the code": {"en": "Searching the code"},
          "Wants to run a command": {"en": "Wants to run a command"},
          "Wants to edit %@": {"en": "Wants to edit {0}"},
          "Wants to open %@": {"en": "Wants to open {0}"},
          "Wants to use %@": {"en": "Wants to use {0}"},
          "The plan is ready for your review.": {"en": "The plan is ready for your review."},
          "%@ is done": {"en": "{0} is done"},
          "Limit": {"en": "Limit"},
          "Week": {"en": "Week"},
          "%lld d": {"en": "{0} d"},
          "%lld h": {"en": "{0} h"},
          "%lld min": {"en": "{0} min"}
        }}
        """, "en");
}

/// <summary>A timer the test fires by hand.</summary>
internal sealed class ManualTimer : IOneShotTimer
{
    public Action? Pending { get; private set; }
    public TimeSpan Delay { get; private set; }

    public void Start(TimeSpan delay, Action elapsed)
    {
        Delay = delay;
        Pending = elapsed;
    }

    public void Cancel() => Pending = null;

    public void Fire()
    {
        var run = Pending;
        Pending = null;
        run?.Invoke();
    }
}

/// <summary>Hook events for the agent tests.</summary>
internal static class AgentFixtures
{
    public static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public static HookPayload Payload(string json) => HookPayload.Decode(json) ?? throw new ExpectationFailed("payload didn't decode");

    public static HookPayload Event(string name, string tool = "", string input = "{}", string cwd = @"C:\\Users\\me\\app") =>
        Payload($$"""{"session_id":"s1","hook_event_name":"{{name}}","cwd":"{{cwd}}","tool_name":"{{tool}}","tool_input":{{input}}}""");
}

public static class AgentTests
{
    private static HookPayload Payload(string json) => AgentFixtures.Payload(json);

    [Test]
    public static void APayloadKeepsItsFieldsAndIgnoresWrongTypes()
    {
        var p = Payload("""
            {"session_id":"abc","hook_event_name":"PreToolUse","cwd":"C:\\Users\\me\\app","tool_name":"Bash",
             "tool_input":{"command":"git status"},"message":42,"transcript_path":"C:\\x.jsonl","extra":[1,2]}
            """);
        Expect.Equal("abc", p.SessionId);
        Expect.Equal<HookEvent?>(HookEvent.PreToolUse, p.Event);
        Expect.Equal("Bash", p.ToolName);
        Expect.Equal("git status", HookJson.String(p.ToolInput, "command"));
        Expect.Equal<string?>(null, p.Message);
        Expect.Equal("app", p.ProjectFolder);
    }

    [Test]
    public static void BrokenOrHugePayloadsAreDropped()
    {
        Expect.Equal<HookPayload?>(null, HookPayload.Decode("""{"hook_event_name":"Stop"}"""));
        Expect.Equal<HookPayload?>(null, HookPayload.Decode("[1]"));
        Expect.Equal<HookPayload?>(null, HookPayload.Decode("{not json"));
        var huge = "{\"session_id\":\"a\",\"hook_event_name\":\"Stop\",\"prompt\":\"" + new string('x', HookPayload.MaxBodySize) + "\"}";
        Expect.Equal<HookPayload?>(null, HookPayload.Decode(huge));
        Expect.Equal<HookEvent?>(null, Payload("""{"session_id":"a","hook_event_name":"SessionStart"}""").Event);
        Expect.Equal<HookEvent?>(null, Payload("""{"session_id":"a","hook_event_name":"1"}""").Event);
        Expect.Equal<JsonElement?>(null, Payload("""{"session_id":"a","hook_event_name":"Stop","tool_input":"x"}""").ToolInput);
    }

    [Test]
    public static void SafeTextLeavesPlainTextAlone()
    {
        var text = new SafeText("git commit -m \"Fix it\"\n\nDone\tnow");
        Expect.Equal("git commit -m \"Fix it\"\n\nDone⇥now", text.Text);
        Expect.False(text.IsSuspicious);
        Expect.False(new SafeText(new string(' ', SafeText.MaxSpaceRun)).IsSuspicious);
        Expect.False(new SafeText("é and ü and 日本 and 😀").IsSuspicious);
    }

    [Test]
    public static void SafeTextShowsHiddenCharacters()
    {
        var bidi = new SafeText("rm -rf \u202Etxt.exe");
        Expect.Equal("rm -rf ⟨U+202E⟩txt.exe", bidi.Text);
        Expect.True(bidi.IsSuspicious);
        Expect.Equal("a⟨U+200B⟩b", new SafeText("a\u200Bb").Text);
        Expect.True(new SafeText("line\r\nnext").IsSuspicious);
        Expect.True(new SafeText("a\u2028b").IsSuspicious);
        var lone = new SafeText("a\uD800b");
        Expect.Equal("a⟨U+D800⟩b", lone.Text);
        Expect.True(lone.IsSuspicious);
    }

    [Test]
    public static void SafeTextCollapsesRunsAndCapsLength()
    {
        Expect.Equal("a⟨13 spaces⟩b", new SafeText("a" + new string(' ', 13) + "b").Text);
        // Spaces on blank lines count as part of the run of line breaks.
        var breaks = new SafeText("a\n \n \n \nb");
        Expect.Equal("a\n⟨4 line breaks⟩\nb", breaks.Text);
        Expect.True(breaks.IsSuspicious);
        Expect.False(new SafeText("a\n\n\nb").IsSuspicious);
        var trailing = new SafeText("a\n\n\n\n\n");
        Expect.Equal("a\n\n\n", trailing.Text);
        Expect.False(trailing.IsSuspicious);
        var marks = new SafeText("e\u0301\u0301\u0301\u0301");
        Expect.True(marks.IsSuspicious);
        Expect.Equal("e\u0301\u0301\u0301", marks.Text);
        var longText = new SafeText(new string('a', SafeText.MaxScalars + 5));
        Expect.True(longText.IsSuspicious);
        Expect.True(longText.Text.EndsWith("\n⟨…⟩", StringComparison.Ordinal));
        Expect.Equal(SafeText.MaxScalars + 4, longText.Text.Length);
    }

    [Test]
    public static void ToolInputsReadAsSortedFieldLines()
    {
        using var doc = JsonDocument.Parse("""{"url":"https://x.com","b":2,"a":"two\nlines","n":null,"list":[true]}""");
        Expect.Equal("a: \"two\nlines\"\nb: 2\nlist: [\n  true\n]\nn: null\nurl: https://x.com", HookJson.FieldLines(doc.RootElement));
        using var odd = JsonDocument.Parse("""{"a b":"x"}""");
        Expect.Equal("{\n  \"a b\": \"x\"\n}", HookJson.FieldLines(odd.RootElement));
        using var empty = JsonDocument.Parse("{}");
        Expect.Equal("{}", HookJson.FieldLines(empty.RootElement));
        using var number = JsonDocument.Parse("""{"x":1.5,"y":3.0}""");
        Expect.Equal("x: 1.5\ny: 3", HookJson.FieldLines(number.RootElement));
    }

    [Test]
    public static void PathsInsideTheProjectAreShortAndOthersWhole()
    {
        Expect.Equal(@"src\Notch.cs", HookPayload.ShortPath(@"C:\Users\me\app\src\Notch.cs", @"C:\Users\me\app"));
        Expect.Equal(@"src\Notch.cs", HookPayload.ShortPath(@"c:\users\me\APP\src\Notch.cs", @"C:\Users\me\app\"));
        Expect.Equal(@"C:\Users\me\secrets.txt", HookPayload.ShortPath(@"C:\Users\me\app\..\secrets.txt", @"C:\Users\me\app"));
        Expect.Equal(@"C:\Users\me\application\x", HookPayload.ShortPath(@"C:\Users\me\application\x", @"C:\Users\me\app"));
        Expect.Equal(@"notes.txt", HookPayload.ShortPath(@"notes.txt", @"C:\Users\me\app"));
    }

    [Test]
    public static void TheProjectIsTheFolderTheTranscriptIsNamedAfter()
    {
        Expect.Equal("C--Users-me-my-app", ProjectRoot.Encoded(@"C:\Users\me\my app"));
        Expect.Equal("C--Users-me--z-", ProjectRoot.Encoded(@"C:\Users\me\ız_"));
        var transcript = @"C:\Users\me\.claude\projects\C--Users-me-my-app\0b1.jsonl";
        Expect.Equal(@"C:\Users\me\my app", ProjectRoot.Find(@"C:\Users\me\my app\docs\api", transcript));
        Expect.Equal<string?>(null, ProjectRoot.Find(@"D:\elsewhere", transcript));

        var session = new AgentSession { Id = "s", Project = "?" }.Located(@"C:\Users\me\my app\docs\api", transcript);
        Expect.Equal("my app", session.Project);
        Expect.Equal(@"docs\api", session.Subfolder);
        Expect.Equal(@"my app › docs\api", session.Place);
        // Without a transcript (Codex) the first folder seen stays the project.
        var codex = new AgentSession { Id = "c", Project = "?" }.Located(@"C:\work\tool", null).Located(@"C:\work\tool\src", null);
        Expect.Equal("tool", codex.Project);
        Expect.Equal("src", codex.Subfolder);
    }

    [Test]
    public static void OnlyTheOneTabWithTheSessionsTitleIsPicked()
    {
        string?[] tabs = ["PowerShell", "\u2733 Tidy up the README", "\u2810 Fix the login bug", null];
        Expect.Equal(1, TerminalTabs.Pick(tabs, "Tidy up the README"));
        Expect.Equal(2, TerminalTabs.Pick(tabs, " fix the login bug "));
        Expect.Equal(-1, TerminalTabs.Pick(tabs, "Write tests"));
        // Too short to tell tabs apart, or the same title in two tabs: no tab is chosen.
        Expect.Equal(-1, TerminalTabs.Pick(tabs, "Fi"));
        Expect.Equal(-1, TerminalTabs.Pick(["\u2733 Fix it", "Fix it again"], "Fix it"));
        Expect.Equal(-1, TerminalTabs.Pick(tabs, null));
    }
}
