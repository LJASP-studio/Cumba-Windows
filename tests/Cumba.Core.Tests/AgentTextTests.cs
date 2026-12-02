using System.Text.Json;
using Cumba.Core.Agents;

namespace Cumba.Core.Tests;

public static class AgentTextTests
{
    [Test]
    public static void APromptsTitleIsItsFirstReadableLine()
    {
        var prompt = "<system-reminder>secret\nstuff</system-reminder>\n\n**Fix** the `notch` in C:\\Users\\me\\app\\Notch.cs please\nsecond line";
        Expect.Equal("Fix the notch in Notch.cs please", AgentText.TitleFromPrompt(prompt));
        Expect.Equal("/model opus", AgentText.TitleFromPrompt("<command-name>/model</command-name>\n<command-args>opus</command-args>"));
        Expect.Equal("see example.com", AgentText.TitleFromPrompt("see https://example.com/a/b?c=1"));
        Expect.Equal("look at notes", AgentText.TitleFromPrompt("look at /Users/me/notes"));
        Expect.Equal<string?>(null, AgentText.TitleFromPrompt("<ide_selection>x</ide_selection> ok"));
        var title = AgentText.TitleFromPrompt(string.Join(" ", Enumerable.Repeat("word", 30)))!;
        Expect.True(title.Length <= 60 && title.EndsWith('…'), title);
        Expect.Equal("Pasted text kept", AgentText.CleanTitle("<pasted_content>Pasted</pasted_content> text kept"));
    }

    [Test]
    public static void APreviewEndsOnAWholeSentence()
    {
        var answer = "First sentence here. Second one is a bit longer than the first. Third.";
        var preview = AgentText.PreviewOf(answer, 50);
        Expect.Equal("First sentence here.", preview.Text);
        Expect.True(preview.IsCut);
        var whole = AgentText.PreviewOf("## Done\n\n- one\n- two", 120);
        Expect.Equal("Done\n• one • two", whole.Text);
        Expect.False(whole.IsCut);
        // A cut never leaves a code tick open; a sentence end too early gives way to a word end.
        Expect.Equal("Run x. Then a very long…", AgentText.PreviewOf("Run x. Then `a very long command that goes on and on`", 30).Text);
    }

    [Test]
    public static void TheFullAnswerKeepsListsAndDropsFences()
    {
        Expect.Equal("Steps:\n• one\n\ncode\n• two", AgentText.Full("Steps:\r\n- one\n\n\n```cs\ncode\n```\n* two\n\n"));
    }

    [Test]
    public static void ANoticeShowsTheFirstSentence()
    {
        Expect.Equal("Done. I changed the notch and its tests.", AgentText.Sentence("Done. I changed the notch and its tests. Then I ran them all."));
    }

    [Test]
    public static void ShellCommandsShowTheirProgram()
    {
        Expect.Equal("git push", AgentText.Command("cd app && git push -u origin x"));
        Expect.Equal("npm run", AgentText.Command("FOO=1 sudo npm run build"));
        Expect.Equal("git status", AgentText.Command(@"C:\tools\git.exe status"));
        Expect.Equal("dotnet build", AgentText.Command("Set-Location C:\\app; dotnet build -c Release"));
        Expect.Equal("ls", AgentText.Command("ls -la"));
        Expect.Equal("git", AgentText.Command("git --version"));
    }

    [Test]
    public static void McpToolsReadAsServerAndTool()
    {
        var strings = AgentStrings.En;
        Expect.Equal("Claude Browser: navigate", AgentText.ToolName("mcp__Claude_Browser__navigate", strings));
        Expect.Equal("send message", AgentText.ToolName("mcp__1a59c906-04da-521d-bda7-7f71b9f9e01c__send_message", strings));
        Expect.Equal("Edit", AgentText.ToolName("Edit", strings));
        Expect.Equal("navigate", HookPayload.ShortToolName("mcp__Claude_Browser__navigate"));
    }

    [Test]
    public static void StepsSayWhatTheAgentDoes()
    {
        var strings = AgentStrings.En;
        JsonElement Input(string json) => JsonDocument.Parse(json).RootElement.Clone();
        Expect.Equal("Editing Notch.cs", AgentStep.Describe("Edit", Input("""{"file_path":"C:\\app\\Notch.cs"}"""), strings));
        Expect.Equal("Running Build the app", AgentStep.Describe("Bash", Input("""{"command":"make","description":"Build the app"}"""), strings));
        Expect.Equal("Running git push", AgentStep.Describe("PowerShell", Input("""{"command":"git push"}"""), strings));
        Expect.Equal("Searching the code", AgentStep.Describe("Grep", null, strings));
        Expect.Equal("Using Claude Browser: navigate", AgentStep.Describe("mcp__Claude_Browser__navigate", null, strings));
        Expect.Equal("Thinking…", AgentStep.Describe(null, null, strings));
    }

    [Test]
    public static void InlineMarkdownBecomesStyledRuns()
    {
        var runs = InlineMarkdown.Parse("Use **bold**, `code` and [a link](https://x.com) in snake_case_name *now*");
        Expect.SequenceEqual(
            new[]
            {
                new InlineRun("Use ", InlineStyle.None), new InlineRun("bold", InlineStyle.Bold), new InlineRun(", ", InlineStyle.None),
                new InlineRun("code", InlineStyle.Code), new InlineRun(" and a link in snake_case_name ", InlineStyle.None),
                new InlineRun("now", InlineStyle.Italic),
            },
            runs);
        Expect.Equal("2 * 3 * 4", InlineMarkdown.PlainText("2 * 3 * 4"));
        Expect.Equal("open `tick", InlineMarkdown.PlainText("open `tick"));
    }

    [Test]
    public static void TranscriptsGiveTitleAndContext()
    {
        var text = string.Join("\n",
            """{"type":"user","message":{"content":"hi"}}""",
            """{"type":"ai-title","aiTitle":"Old title"}""",
            """{"type":"assistant","message":{"usage":{"input_tokens":10,"cache_creation_input_tokens":20000,"cache_read_input_tokens":30000}}}""",
            """{"type":"ai-title","aiTitle":"Notch fixes"}""",
            """{"type":"custom-title","customTitle":"Mine"}""",
            "{broken");
        var summary = TranscriptReader.Parse(text);
        Expect.Equal("Mine", summary.Title);
        Expect.Equal("Notch fixes", summary.GeneratedTitle);
        Expect.Equal<int?>(50010, summary.ContextTokens);
        Expect.Near(0.25005, summary.ContextFraction ?? 0);
        var big = TranscriptReader.Parse("""{"type":"assistant","message":{"usage":{"input_tokens":300000}}}""");
        Expect.Equal(1_000_000, big.ContextLimit);

        Expect.True(TranscriptReader.EndsInInterruptText(string.Join("\n",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"working"}]}}""",
            """{"type":"user","message":{"content":[{"type":"text","text":"[Request interrupted by user]"}]}}""",
            """{"type":"system","isMeta":true}""")));
        Expect.False(TranscriptReader.EndsInInterruptText("""{"type":"assistant","message":{"content":"done"}}"""));
    }

    [Test]
    public static void OnlyTranscriptsInsideTheProjectsFolderAreRead()
    {
        var home = TestData.TempFolder();
        try
        {
            var folder = Path.Combine(home, ".claude", "projects", "C--app");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "s1.jsonl");
            File.WriteAllText(file, """{"type":"custom-title","customTitle":"From disk"}""" + "\n");
            Expect.Equal(file, TranscriptReader.Allowed(file, home));
            Expect.Equal("From disk", TranscriptReader.Read(file)?.Title);
            Expect.Equal<string?>(null, TranscriptReader.Allowed(Path.Combine(folder, "..", "..", "..", "x.jsonl"), home));
            Expect.Equal<string?>(null, TranscriptReader.Allowed(Path.Combine(folder, "s1.txt"), home));
            Expect.Equal<string?>(null, TranscriptReader.Allowed("s1.jsonl", home));
            Expect.True(TranscriptReader.LooksAllowed(file, home));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [Test]
    public static void CodexRolloutsGiveContextAndLimits()
    {
        var text = string.Join("\n",
            """{"timestamp":"2026-11-30T12:00:00Z","payload":{"type":"token_count","info":null}}""",
            """{"timestamp":"2026-11-30T12:00:00Z","payload":{"type":"token_count","info":{"model_context_window":200000,"last_token_usage":{"total_tokens":50000}},"rate_limits":{"primary":{"used_percent":34,"window_minutes":300,"resets_in_seconds":60},"secondary":{"used_percent":12,"window_minutes":10080,"resets_at":1800000000}}}}""",
            """{"payload":{"type":"agent_message"}}""");
        var summary = CodexRollout.Parse(text);
        Expect.Near(0.25, summary.ContextFraction ?? 0);
        Expect.Equal(2, summary.Limits.Count);
        Expect.Near(0.34, summary.Limits[0].UsedFraction);
        Expect.Equal<int?>(300, summary.Limits[0].WindowMinutes);
        Expect.Equal<DateTimeOffset?>(new DateTimeOffset(2026, 11, 30, 12, 1, 0, TimeSpan.Zero), summary.Limits[0].ResetsAt);
        Expect.Equal<DateTimeOffset?>(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), summary.Limits[1].ResetsAt);

        var index = string.Join("\n",
            """{"id":"abc-123","thread_name":"First"}""",
            """{"id":"other","thread_name":"Not this"}""",
            """{"id":"abc-123","thread_name":"Renamed"}""");
        Expect.Equal("Renamed", CodexIndex.TitleInIndex("abc-123", index));
        Expect.Equal<string?>(null, CodexIndex.TitleInIndex("zzz", index));
    }

    [Test]
    public static void CodexFilesComeFromCodexHomeWhenItIsSet()
    {
        Expect.Equal(@"C:\Users\me\.codex", CodexHome.Folder(@"C:\Users\me", null));
        Expect.Equal(@"C:\Users\me\.codex", CodexHome.Folder(@"C:\Users\me", "  "));
        Expect.Equal(@"D:\tools\codex", CodexHome.Folder(@"C:\Users\me", @"D:\tools\codex"));
        Expect.Equal(@"D:\tools\codex\sessions", CodexRollout.Root(@"D:\tools\codex"));
        Expect.Equal(@"D:\tools\codex\session_index.jsonl", CodexIndex.FilePath(@"D:\tools\codex"));
    }
}
