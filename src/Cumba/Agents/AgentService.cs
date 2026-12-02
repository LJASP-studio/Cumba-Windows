using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Interop;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Agents;

/// <summary>
/// Claude Code and Codex sessions as their hooks report them, the requests waiting for the
/// user, and the live activities they cause; the Mac's ClaudeCodeService. Lives on the UI
/// thread. Nothing is written to disk and no payload is logged; the agents' own files are only
/// read, off the UI thread (AgentService.Files.cs).
/// </summary>
internal sealed partial class AgentService
{
    /// <summary>The Mac's settings keys (AppSettings.Extra).</summary>
    public const string ShowsSessionListKey = "showsSessionList";
    public const string AnswersInNotchKey = "answersInNotch";

    private static readonly TimeSpan EndedRemoval = TimeSpan.FromSeconds(60);

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly AgentSessionStore store = new();
    private readonly PermissionBroker broker;
    private readonly Dictionary<string, UiTimer> removals = [];

    public AgentService(DispatcherQueue queue, AppModel model, LiveActivities live)
    {
        this.queue = queue;
        this.model = model;
        this.live = live;
        broker = new PermissionBroker(() => new UiTimer(queue));
        broker.PendingChanged += OnPendingChanged;
        workingPeek = new AgentWorkingPeek(Strings["Working"]);
        ReadSettings();
        model.Changed += what =>
        {
            if ((what & ModelChange.Widgets) != 0 && ReadSettings())
            {
                Changed?.Invoke();
            }
        };
    }

    /// <summary>Sessions or pending requests changed, or a setting the views use.</summary>
    public event Action? Changed;

    /// <summary>Most recently updated first.</summary>
    public IReadOnlyList<AgentSession> Sessions => store.Sessions;

    /// <summary>Requests waiting for the user, oldest first; the notch shows the first one and the count.</summary>
    public IReadOnlyList<PermissionRequest> Pending => broker.Pending;

    /// <summary>Which requests can be allowed from the notch (Settings); applies to requests that arrive afterwards.</summary>
    public NotchApprovals Approvals { get; private set; } = NotchApprovalsRules.Default;

    /// <summary>With several sessions, the widget lists them instead of showing "+N".</summary>
    public bool ShowsSessionList { get; private set; } = true;

    /// <summary>Questions and plans can be answered in the notch; otherwise only in the agent.</summary>
    public bool AnswersInNotch { get; private set; } = true;

    private Localizer Strings => model.Strings;

    /// <summary>
    /// Runs on the UI thread for each hook event. Returns the response body to print ("" for
    /// none). A permission request waits for the user's decision; <paramref name="cancelled"/>
    /// fires when the hook process went away, and the request is then left to the terminal.
    /// </summary>
    public Task<string> ReceiveAsync(AgentKind agent, string body, AgentOrigin origin, CancellationToken cancelled)
    {
        if (HookPayload.Decode(body) is not { } payload || payload.Event is not { } hookEvent)
        {
            return Task.FromResult("");
        }
        var window = WindowOf(origin);
        if (hookEvent == HookEvent.PermissionRequest)
        {
            return RespondAsync(payload, agent, window, cancelled);
        }
        // UserPromptSubmit holds the model until the hook ends, so answer before doing any work.
        queue.Post("agent event", () => Handle(payload, hookEvent, agent, window));
        return Task.FromResult("");
    }

    /// <summary>
    /// The status line bridge's input: the exact context fill and the plan's limits of a
    /// session Cumba already follows. Nothing else in it is read or kept.
    /// </summary>
    public void ReceiveStatusLine(string body)
    {
        if (StatusLine.Parse(body) is not { } input)
        {
            return;
        }
        var first = store.Find(input.SessionId) is { HasStatusLine: false };
        if (store.SetUsage(input.SessionId, input.ContextFraction, input.Limits, fromStatusLine: true))
        {
            if (first)
            {
                Log.Write($"status line reached a session");
            }
            Changed?.Invoke();
        }
    }

    /// <summary>Answers a waiting request; Allow and answers reach the agent only when the request offered them.</summary>
    public void Answer(PermissionRequest request, AgentDecision decision) => broker.Resolve(request.Id, decision);

    /// <summary>True when the window the session's hook came from is still there, owned by the same program.</summary>
    public bool CanOpenTerminal(AgentSession session)
    {
        var current = store.Find(session.Id) ?? session;
        return current.Window != 0 && AgentsNative.IsWindowVisible(current.Window)
            && AgentsNative.WindowProcess(current.Window) == current.WindowProcess;
    }

    /// <summary>
    /// Brings the terminal or editor the session runs in to the front, in Windows Terminal on
    /// the session's own tab; never starts one. False when it isn't known or is gone, so the
    /// caller can open the panel instead.
    /// </summary>
    public bool OpenTerminal(AgentSession session)
    {
        if (!CanOpenTerminal(session))
        {
            return false;
        }
        var current = store.Find(session.Id) ?? session;
        var window = current.Window;
        if (AgentsNative.IsIconic(window))
        {
            AgentsNative.ShowWindow(window, AgentsNative.SW_RESTORE);
        }
        var shown = AgentsNative.SetForegroundWindow(window);
        var terminal = TerminalTabSelector.Handles(window);
        Log.Write($"terminal opened: {shown}, windows terminal {terminal}");
        if (current.Title is { } title && terminal)
        {
            TerminalTabSelector.Select(window, title);
        }
        return shown;
    }

    private bool ReadSettings()
    {
        var settings = model.Settings;
        var approvals = NotchApprovalsRules.Parse(settings.GetText(NotchApprovalsRules.SettingsKey));
        var list = settings.GetFlag(ShowsSessionListKey, true);
        var answers = settings.GetFlag(AnswersInNotchKey, true);
        var changed = approvals != Approvals || list != ShowsSessionList || answers != AnswersInNotch;
        Approvals = approvals;
        ShowsSessionList = list;
        AnswersInNotch = answers;
        return changed;
    }

    /// <summary>The hook's window and the process that owns it now, so a reused handle never brings up another program.</summary>
    private static (nint Window, uint Process) WindowOf(AgentOrigin origin)
    {
        if (origin.Window == 0)
        {
            return (0, 0);
        }
        var process = AgentsNative.WindowProcess(origin.Window);
        return process == 0 ? (0, 0) : (origin.Window, process);
    }

    /// <summary>Every event but permission requests: the session's state, title and notices.</summary>
    private void Handle(HookPayload payload, HookEvent hookEvent, AgentKind agent, (nint Window, uint Process) window)
    {
        var id = payload.SessionId;
        switch (hookEvent)
        {
            case HookEvent.UserPromptSubmit:
                broker.ResolveAll(id);
                Update(id, payload, SessionState.Working, step: AgentStep.Thinking(Strings));
                store.SetTitle(id, payload.SessionTitle is { } custom ? AgentText.CleanTitle(custom) : null, TitleSource.Custom);
                store.SetTitle(id, payload.Prompt is { } prompt ? AgentText.TitleFromPrompt(prompt) : null, TitleSource.Prompt);
                RefreshTranscript(id, payload.TranscriptPath, force: true);
                break;
            case HookEvent.PreToolUse:
                Update(id, payload, SessionState.Working, step: AgentStep.Describe(payload.ToolName, payload.ToolInput, Strings));
                break;
            case HookEvent.PostToolUse:
                broker.ResolveQuestions(id, payload.ToolName);
                Update(id, payload, SessionState.Working, step: AgentStep.Thinking(Strings));
                RefreshTranscript(id, payload.TranscriptPath, force: false);
                break;
            case HookEvent.Notification:
                // A pending request or a question already shows; skip the duplicate notice.
                if (payload.NotificationType == "permission_prompt"
                    && (broker.HasPending(id) || store.Find(id)?.State == SessionState.WaitingInput))
                {
                    return;
                }
                Update(id, payload, SessionState.WaitingInput);
                Notify(AgentNotice.Waiting, id, agent, payload.Message);
                break;
            case HookEvent.Stop:
                broker.ResolveAll(id);
                Update(id, payload, SessionState.Done, detail: payload.LastAssistantMessage);
                RefreshTranscript(id, payload.TranscriptPath, force: true);
                Notify(AgentNotice.Done, id, agent, payload.LastAssistantMessage);
                break;
            case HookEvent.StopFailure:
                broker.ResolveAll(id);
                var error = payload.Error ?? "unknown";
                Update(id, payload, SessionState.Failed, detail: payload.LastAssistantMessage, error: error);
                Notify(AgentNotice.Failed, id, agent, error);
                break;
            case HookEvent.SessionEnd:
                broker.ResolveAll(id);
                Update(id, payload, SessionState.Ended);
                ScheduleRemoval(id);
                break;
        }
        store.Tag(id, agent, window.Window, window.Process);
        if (agent == AgentKind.Codex && hookEvent != HookEvent.SessionEnd)
        {
            RefreshCodex(id, payload.TranscriptPath);
        }
        UpdateWorkingActivity();
        Changed?.Invoke();
    }

    private async Task<string> RespondAsync(HookPayload payload, AgentKind agent, (nint, uint) window, CancellationToken cancelled)
    {
        var decision = await RequestPermissionAsync(payload, agent, window, cancelled);
        return PermissionBroker.ResponseBody(decision, payload.ToolName, payload.ToolInput);
    }

    /// <summary>Shows the request in the notch and waits for the user's decision.</summary>
    private async Task<AgentDecision> RequestPermissionAsync(HookPayload payload, AgentKind agent, (nint Window, uint Process) window, CancellationToken cancelled)
    {
        var id = payload.SessionId;
        var now = DateTimeOffset.Now;
        if (payload.IsQuestion)
        {
            ShowQuestion(payload, agent, window);
            if (!AnswersInNotch || AgentRequests.Question(payload, store.Find(id), agent, Approvals, Strings, now) is not { } question)
            {
                return AgentDecision.AskInTerminal;
            }
            var answer = await Decide(question, cancelled);
            if (!broker.HasPending(id) && store.Find(id)?.State == SessionState.WaitingInput && answer.Kind != DecisionKind.AskInTerminal)
            {
                Update(id, payload, SessionState.Working, step: AgentStep.Thinking(Strings));
                UpdateWorkingActivity();
                Changed?.Invoke();
            }
            return answer;
        }
        Update(id, payload, SessionState.WaitingPermission);
        store.Tag(id, agent, window.Window, window.Process);
        var request = AgentRequests.Permission(payload, store.Find(id), agent, Approvals, Strings, now);
        UpdateWorkingActivity();
        var decision = await Decide(request, cancelled);
        // A session stopped meanwhile stays stopped.
        if (!broker.HasPending(id) && store.Find(id)?.State == SessionState.WaitingPermission)
        {
            Update(id, payload, SessionState.Working, step: AgentStep.Thinking(Strings));
            UpdateWorkingActivity();
            Changed?.Invoke();
        }
        return decision;
    }

    /// <summary>Waits in the broker; a hook that went away leaves its request to the terminal.</summary>
    private Task<AgentDecision> Decide(PermissionRequest request, CancellationToken cancelled)
    {
        var decision = broker.Decide(request);
        if (cancelled.CanBeCanceled)
        {
            var registration = cancelled.Register(() =>
                queue.Post("agent request cancelled", () => broker.Resolve(request.Id, AgentDecision.AskInTerminal)));
            _ = decision.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        }
        return decision;
    }

    /// <summary>A question or a plan to approve: the agent asks it in its own window too, and the notch says so until it's answered.</summary>
    private void ShowQuestion(HookPayload payload, AgentKind agent, (nint Window, uint Process) window)
    {
        var question = payload.QuestionText(Strings["The plan is ready for your review."]) is { } text ? new SafeText(text).Text : null;
        Update(payload.SessionId, payload, SessionState.WaitingInput, detail: question, kind: DetailKind.Question);
        store.Tag(payload.SessionId, agent, window.Window, window.Process);
        Notify(payload.ToolName == "ExitPlanMode" ? AgentNotice.Plan : AgentNotice.Question, payload.SessionId, agent, question);
        UpdateWorkingActivity();
        Changed?.Invoke();
    }

    private void Update(
        string id, HookPayload payload, SessionState state, string? detail = null, DetailKind kind = DetailKind.Reply,
        string? step = null, string? error = null)
    {
        if (removals.Remove(id, out var removal))
        {
            removal.Cancel();
        }
        var (_, isNew) = store.Update(id, payload, state, payload.ProjectName(Strings), DateTimeOffset.Now, detail, kind, step, error);
        if (TranscriptReader.LooksAllowed(payload.TranscriptPath, Home))
        {
            transcripts[id] = payload.TranscriptPath!;
        }
        FollowTurn(id);
        // A session first seen mid-turn gets its title without waiting for the next prompt.
        if (isNew)
        {
            RefreshTranscript(id, payload.TranscriptPath, force: true);
        }
    }

    /// <summary>Ended sessions leave the list after a minute.</summary>
    private void ScheduleRemoval(string id)
    {
        var timer = new UiTimer(queue);
        removals[id] = timer;
        timer.Start(EndedRemoval, () =>
        {
            removals.Remove(id);
            if (store.RemoveIfEnded(id))
            {
                Forget(id);
                Changed?.Invoke();
            }
        });
    }

    private void OnPendingChanged()
    {
        UpdatePermissionActivity();
        Changed?.Invoke();
    }
}
