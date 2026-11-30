using System.Text.Json;
using Cumba.Core.Agents;

namespace Cumba.Core.Tests;

public static class AgentRequestTests
{
    private static readonly DateTimeOffset T0 = AgentFixtures.T0;

    private static HookPayload Event(string name, string tool = "", string input = "{}") => AgentFixtures.Event(name, tool, input);

    [Test]
    public static void TheBrokerAnswersWithTheDecisionOrAsksInTheTerminal()
    {
        var timers = new List<ManualTimer>();
        var broker = new PermissionBroker(() =>
        {
            var timer = new ManualTimer();
            timers.Add(timer);
            return timer;
        });
        var changes = 0;
        broker.PendingChanged += () => changes++;
        var allowed = new PermissionRequest { SessionId = "s1", Project = "p", ToolName = "Edit", Detail = "x", CanAllow = true };
        var blocked = allowed with { Id = Guid.NewGuid(), SessionId = "s2", ToolName = "Bash", CanAllow = false };
        var first = broker.Decide(allowed);
        var second = broker.Decide(blocked);
        Expect.Equal(2, broker.Pending.Count);
        Expect.Equal(PermissionBroker.DefaultTimeout, timers[0].Delay);
        broker.Resolve(allowed.Id, AgentDecision.Allow);
        Expect.Equal(DecisionKind.Allow, first.Result.Kind);
        Expect.True(timers[0].Pending is null, "answered request's timer is cancelled");
        // Allow can't reach the agent for a request that didn't offer it.
        broker.Resolve(blocked.Id, AgentDecision.Allow);
        Expect.Equal(DecisionKind.AskInTerminal, second.Result.Kind);
        Expect.Equal(0, broker.Pending.Count);
        Expect.Equal(4, changes);

        var late = broker.Decide(allowed with { Id = Guid.NewGuid() });
        timers[^1].Fire();
        Expect.Equal(DecisionKind.AskInTerminal, late.Result.Kind);

        var a = broker.Decide(allowed with { Id = Guid.NewGuid() });
        var b = broker.Decide(allowed with { Id = Guid.NewGuid(), SessionId = "other" });
        broker.ResolveAll("s1");
        Expect.Equal(DecisionKind.AskInTerminal, a.Result.Kind);
        Expect.False(b.IsCompleted);
        Expect.True(broker.HasPending("other"));
    }

    [Test]
    public static void AnswersPassOnlyWhenEveryQuestionHasItsOwnLabels()
    {
        var input = """{"questions":[{"question":"Which?","options":[{"label":"A"},{"label":"B"}]},{"question":"Also?","multiSelect":true,"options":[{"label":"X"},{"label":"Y","description":"why"}]}]}""";
        var payload = Event("PermissionRequest", "AskUserQuestion", input);
        var request = AgentRequests.Question(payload, null, AgentKind.Claude, NotchApprovals.ExceptShell, AgentStrings.En, T0)!;
        Expect.Equal(RequestKind.Questions, request.Kind);
        Expect.True(request.CanAllow);
        Expect.Equal("Which?", request.Headline);
        Expect.Equal("X, Y", request.Questions[1].Answer(new HashSet<int> { 1, 0 }));
        Expect.Equal<string?>(null, request.Questions[0].Answer(new HashSet<int> { 0, 1 }));

        var broker = new PermissionBroker(() => new ManualTimer());
        var good = broker.Decide(request);
        broker.Resolve(request.Id, AgentDecision.WithAnswers(new Dictionary<string, string> { ["Which?"] = "B", ["Also?"] = "X, Y" }));
        Expect.Equal(DecisionKind.Answers, good.Result.Kind);
        var wrong = broker.Decide(request with { Id = Guid.NewGuid() });
        broker.Resolve(broker.Pending[0].Id, AgentDecision.WithAnswers(new Dictionary<string, string> { ["Which?"] = "C", ["Also?"] = "X" }));
        Expect.Equal(DecisionKind.AskInTerminal, wrong.Result.Kind);
    }

    [Test]
    public static void QuestionsThatCantBeToldApartAreNotAnsweredInTheNotch()
    {
        JsonElement Input(string json) => JsonDocument.Parse(json).RootElement.Clone();
        Expect.True(AgentQuestion.Parse(Input("""{"questions":[{"question":"Q","options":[{"label":"A"},{"label":"A"}]}]}""")) is null);
        Expect.True(AgentQuestion.Parse(Input("""{"questions":[{"question":"Q","options":[{"label":"A"}]},{"question":"Q","options":[{"label":"B"}]}]}""")) is null);
        Expect.True(AgentQuestion.Parse(Input("""{"questions":[{"question":"Q","options":[]}]}""")) is null);
        Expect.True(AgentQuestion.Parse(Input("""{"questions":[]}""")) is null);
        var hidden = AgentQuestion.Parse(Input("""{"questions":[{"question":"Q\u202E","options":[{"label":"A"}]}]}"""))!;
        Expect.True(hidden[0].IsSuspicious);
    }

    [Test]
    public static void ResponseBodiesAreTheMacs()
    {
        Expect.Equal("""{"hookSpecificOutput":{"decision":{"behavior":"allow"},"hookEventName":"PermissionRequest"}}""",
            PermissionBroker.ResponseBody(AgentDecision.Allow, "Bash"));
        Expect.Equal("""{"hookSpecificOutput":{"decision":{"behavior":"deny","message":"Denied in Cumba."},"hookEventName":"PermissionRequest"}}""",
            PermissionBroker.ResponseBody(AgentDecision.Deny, "Bash"));
        Expect.Equal("", PermissionBroker.ResponseBody(AgentDecision.AskInTerminal, "Bash"));
        Expect.Equal("""{"hookSpecificOutput":{"decision":{"behavior":"deny","message":"The user wants changes to the plan. Keep planning and ask again."},"hookEventName":"PermissionRequest"}}""",
            PermissionBroker.ResponseBody(AgentDecision.Deny, "ExitPlanMode"));
        using var plan = JsonDocument.Parse("""{"plan":"Do it","b":{"z":1,"a":2}}""");
        Expect.Equal("""{"hookSpecificOutput":{"decision":{"behavior":"allow","updatedInput":{"b":{"a":2,"z":1},"plan":"Do it"}},"hookEventName":"PermissionRequest"}}""",
            PermissionBroker.ResponseBody(AgentDecision.Allow, "ExitPlanMode", plan.RootElement));
        using var questions = JsonDocument.Parse("""{"questions":[],"answers":{"old":"x"}}""");
        var answers = AgentDecision.WithAnswers(new Dictionary<string, string> { ["Which?"] = "B" });
        Expect.Equal("""{"hookSpecificOutput":{"decision":{"behavior":"allow","updatedInput":{"answers":{"Which?":"B"},"questions":[]}},"hookEventName":"PermissionRequest"}}""",
            PermissionBroker.ResponseBody(answers, "AskUserQuestion", questions.RootElement));
        Expect.Equal("", PermissionBroker.ResponseBody(answers, "Bash"));
    }

    [Test]
    public static void ShellToolsNeedTheTerminalByDefault()
    {
        Expect.Equal(NotchApprovals.ExceptShell, NotchApprovalsRules.Parse(null));
        Expect.Equal(NotchApprovals.All, NotchApprovalsRules.Parse("all"));
        Expect.False(NotchApprovals.ExceptShell.Allows("Bash"));
        Expect.False(NotchApprovals.ExceptShell.Allows("PowerShell"));
        Expect.False(NotchApprovals.ExceptShell.Allows("exec_command"));
        Expect.True(NotchApprovals.ExceptShell.Allows("Edit"));
        Expect.False(NotchApprovals.Never.Allows("Edit"));
        Expect.Equal("exceptShell", NotchApprovals.ExceptShell.RawValue());
    }

    [Test]
    public static void PermissionRequestsSayWhatTheyWant()
    {
        var edit = AgentRequests.Permission(
            Event("PermissionRequest", "Edit", """{"file_path":"C:\\Users\\me\\app\\src\\Notch.cs"}"""),
            null, AgentKind.Claude, NotchApprovals.ExceptShell, AgentStrings.En, T0);
        Expect.Equal("Wants to edit Notch.cs", edit.Headline);
        Expect.Equal(@"src\Notch.cs", edit.Detail);
        Expect.Equal("app", edit.Project);
        Expect.True(edit.CanAllow);

        var shell = AgentRequests.Permission(
            Event("PermissionRequest", "PowerShell", """{"command":"Remove-Item x","description":"Clean up"}"""),
            null, AgentKind.Claude, NotchApprovals.ExceptShell, AgentStrings.En, T0);
        Expect.Equal("Wants to run a command", shell.Headline);
        Expect.Equal("Remove-Item x", shell.Detail);
        Expect.Equal("Clean up", shell.Note);
        Expect.False(shell.CanAllow);

        var hidden = AgentRequests.Permission(
            Event("PermissionRequest", "WebFetch", """{"url":"https://example.com/a\u202Eb"}"""),
            null, AgentKind.Claude, NotchApprovals.All, AgentStrings.En, T0);
        Expect.True(hidden.IsSuspicious);
        Expect.False(hidden.CanAllow);

        var mcp = AgentRequests.Permission(
            Event("PermissionRequest", "mcp__Claude_Browser__navigate", """{"url":"x"}"""),
            null, AgentKind.Claude, NotchApprovals.All, AgentStrings.En, T0);
        Expect.Equal("Wants to use Claude Browser: navigate", mcp.Headline);
        Expect.Equal("url: x", mcp.Detail);
    }

    [Test]
    public static void SessionsKeepTheirBestTitleAndCurrentStep()
    {
        var store = new AgentSessionStore();
        var payload = Event("UserPromptSubmit");
        var (session, isNew) = store.Update("s1", payload, SessionState.Working, "app", T0, step: "Thinking…");
        Expect.True(isNew);
        Expect.Equal("Thinking…", session.Step);
        Expect.True(store.SetTitle("s1", "From the prompt", TitleSource.Prompt));
        Expect.False(store.SetTitle("s1", "A later prompt", TitleSource.Prompt));
        Expect.True(store.SetTitle("s1", "Claude's title", TitleSource.Generated));
        Expect.True(store.SetTitle("s1", "Mine", TitleSource.Custom));
        Expect.False(store.SetTitle("s1", "Claude's again", TitleSource.Generated));
        Expect.Equal("Mine", store.Find("s1")!.DisplayTitle);

        store.Update("s2", payload with { SessionId = "s2" }, SessionState.Working, "app", T0.AddSeconds(1));
        Expect.Equal("s2", store.Sessions[0].Id);
        // A step is kept while working and dropped otherwise.
        store.Update("s1", payload, SessionState.Working, "app", T0.AddSeconds(2));
        Expect.Equal("Thinking…", store.Find("s1")!.Step);
        store.Update("s1", payload, SessionState.Done, "app", T0.AddSeconds(3), detail: "All done.");
        Expect.Equal<string?>(null, store.Find("s1")!.Step);
        Expect.Equal("All done.", store.Find("s1")!.Detail);
        Expect.False(store.MarkStopped("s1"));
        Expect.True(store.MarkStopped("s2"));
        Expect.Equal(SessionState.Stopped, store.Find("s2")!.State);
        Expect.False(store.RemoveIfEnded("s2"));
    }

    [Test]
    public static void TheWaitingAndWorkingSessionsAreListedFirst()
    {
        AgentSession S(string id, SessionState state, int second) =>
            new() { Id = id, Project = "p", State = state, UpdatedAt = T0.AddSeconds(second) };
        var listed = AgentPanelState.Listed([S("done", SessionState.Done, 9), S("work", SessionState.Working, 1), S("ask", SessionState.WaitingInput, 0), S("work2", SessionState.Working, 5)]);
        Expect.SequenceEqual(new[] { "ask", "work2", "work", "done" }, listed.Select(s => s.Id));

        var state = new AgentPanelState();
        var sessions = new[] { S("a", SessionState.Done, 3), S("b", SessionState.Working, 2) };
        Expect.Equal("b", state.Session(sessions)?.Id);
        Expect.True(state.IsListShown(sessions, showsSessionList: true));
        Expect.False(state.IsListShown(sessions, showsSessionList: false));
        Expect.Equal("a", state.NextSessionId(sessions));
    }

    [Test]
    public static void UsageLimitsReadShort()
    {
        UsageLimit[] limits = [new(0.34, 300, null), new(0.12, 7 * 24 * 60, null), new(0.5, null, null), new(0.01, 90, null), new(1, 2 * 24 * 60, null)];
        Expect.Equal("5 h 34% · Week 12% · Limit 50% · 90 min 1% · 2 d 100%", AgentLimitText.Line(limits, AgentStrings.En));
    }
}
