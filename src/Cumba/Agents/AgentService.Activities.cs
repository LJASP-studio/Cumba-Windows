using Cumba.Core.Agents;
using Cumba.Core.Live;
using Cumba.Notch;
using Cumba.Shell;

namespace Cumba.Agents;

/// <summary>The latest notice an agent gave, for a line under the notch: what it is, whose, and its first sentence.</summary>
/// <param name="Title">"Claude is done".</param>
/// <param name="Message">The first sentence of the answer, question or error, on one line; null when there's none.</param>
/// <param name="Context">The session's title.</param>
internal sealed record AgentNoticeInfo(AgentNotice Notice, AgentKind Agent, string SessionId, string Title, string? Message, string? Context);

/// <summary>What the agents show beside the closed notch: the working ring, notices and waiting requests.</summary>
internal sealed partial class AgentService
{
    public const string PermissionActivityId = "claude.permission";
    public const string StatusActivityId = "claude.status";
    public const string WorkingActivityId = "claude.working";

    private readonly AgentWorkingPeek workingPeek;
    private readonly AgentNoticePeek noticePeek = new();
    private readonly AgentPermissionPeek permissionPeek = new();
    /// <summary>The session and notice the status activity shows.</summary>
    private (string Session, AgentNotice Notice)? shownNotice;
    private UiTimer? noticeExpiry;
    /// <summary>The request the permission notification was last shown for; it opens once per request.</summary>
    private Guid? notifiedRequest;

    /// <summary>The notice beside the notch now; null once it's gone or answered.</summary>
    public AgentNoticeInfo? Notice { get; private set; }

    /// <summary>
    /// A ring beside the notch while any session works. A question stays beside the notch until
    /// its session moves on.
    /// </summary>
    private void UpdateWorkingActivity()
    {
        if (shownNotice is { } shown && shown.Notice.WaitsForUser() && store.Find(shown.Session)?.State != SessionState.WaitingInput)
        {
            live.Dismiss(StatusActivityId);
            shownNotice = null;
            Notice = null;
            noticeExpiry?.Cancel();
        }
        if (store.Sessions.FirstOrDefault(s => s.State == SessionState.Working) is not { } working)
        {
            live.Dismiss(WorkingActivityId);
            return;
        }
        workingPeek.Set(working.Agent);
        live.Show(WorkingActivityId, LivePriority.ClaudeWorking, workingPeek);
    }

    /// <summary>
    /// Requests waiting in the panel: the agent's mark and a raised hand beside the notch until
    /// they're answered. Questions and plans have their own notice.
    /// </summary>
    private void UpdatePermissionActivity()
    {
        var requests = broker.Pending.Where(r => r.Kind == RequestKind.Permission).ToList();
        if (requests.Count == 0)
        {
            live.Dismiss(PermissionActivityId);
            notifiedRequest = null;
            return;
        }
        var first = requests[0];
        var agent = first.Agent;
        var title = AgentNotice.Permission.Title(agent, Strings);
        permissionPeek.Set(agent, requests.Count, title);
        if (notifiedRequest == first.Id)
        {
            live.Show(PermissionActivityId, LivePriority.ClaudePermission, permissionPeek);
            return;
        }
        notifiedRequest = first.Id;
        // Answered in the panel, which Review opens.
        var notification = new Live.LiveNotification(
            AgentNoticeIcon.Build(agent, AgentNotice.Permission, title), title,
            OneLine(string.IsNullOrEmpty(first.Detail) ? first.Headline : first.Detail),
            string.IsNullOrEmpty(first.SessionTitle) ? first.Project : first.SessionTitle,
            Strings["Review"], () => false, agent.Color().ToColor(), TimeSpan.FromSeconds(10));
        live.Show(PermissionActivityId, LivePriority.ClaudePermission, permissionPeek, notification);
    }

    /// <summary>
    /// A notice beside the notch: the agent's mark and a badge. Questions stay until answered;
    /// the rest go away after a few seconds.
    /// </summary>
    private void Notify(AgentNotice notice, string id, AgentKind agent, string? message)
    {
        var title = notice.Title(agent, Strings);
        noticePeek.Set(agent, notice, title);
        shownNotice = (id, notice);
        var line = message is null ? null : OneLine(AgentText.Sentence(message));
        Notice = new AgentNoticeInfo(notice, agent, id, title, string.IsNullOrEmpty(line) ? null : line, store.Find(id)?.DisplayTitle);
        // As the Mac's: under the notch first, then folded beside it; a question the panel can
        // answer opens the panel, anything else brings the agent's window forward.
        var notification = new Live.LiveNotification(
            AgentNoticeIcon.Build(agent, notice, title), title, Notice.Message, Notice.Context,
            Strings["Open"],
            () => !broker.Pending.Any(r => r.SessionId == id) && store.Find(id) is { } session && OpenTerminal(session),
            agent.Color().ToColor(), notice.WaitsForUser() ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(6));
        live.Show(StatusActivityId, LivePriority.ClaudeStatus, noticePeek, notification, notice.WaitsForUser() ? null : AgentNotices.Duration);
        noticeExpiry ??= new UiTimer(queue);
        noticeExpiry.Cancel();
        if (!notice.WaitsForUser())
        {
            noticeExpiry.Start(TimeSpan.FromSeconds(6) + AgentNotices.Duration, () =>
            {
                shownNotice = null;
                Notice = null;
                Changed?.Invoke();
            });
        }
    }

    /// <summary>One line of at most 160 characters.</summary>
    private static string OneLine(string text) =>
        HookPayload.Truncate(string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), 160);
}
