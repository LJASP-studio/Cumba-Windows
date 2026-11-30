using Cumba.Core.Localization;
using Cumba.Core.Themes;

namespace Cumba.Core.Agents;

/// <summary>What an agent wants the user to know, shown beside the notch as the agent's mark and a badge.</summary>
public enum AgentNotice
{
    Question,
    /// <summary>A plan waiting for approval (ExitPlanMode).</summary>
    Plan,
    Waiting,
    Permission,
    Done,
    Failed,
}

public static class AgentNotices
{
    /// <summary>How long a notice that doesn't wait for the user stays beside the notch.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(4);

    /// <summary>The notice's title, which says what kind of notice it is; also its Narrator name.</summary>
    public static string Title(this AgentNotice notice, AgentKind agent, Localizer strings) => strings.Format(notice switch
    {
        AgentNotice.Question => "%@ is asking a question",
        AgentNotice.Plan => "%@ has a plan for you to review",
        AgentNotice.Waiting => "%@ is waiting for you",
        AgentNotice.Permission => "%@ needs your permission",
        AgentNotice.Done => "%@ is done",
        _ => "%@ stopped with an error",
    }, agent.Name());

    public static HexColor Color(this AgentNotice notice) => notice switch
    {
        AgentNotice.Done => ThemeLook.SystemGreen,
        AgentNotice.Failed => ThemeLook.SystemRed,
        _ => ThemeLook.SystemOrange,
    };

    /// <summary>Stays beside the notch until the user answers; the others go away on their own.</summary>
    public static bool WaitsForUser(this AgentNotice notice) =>
        notice is AgentNotice.Question or AgentNotice.Plan or AgentNotice.Permission;
}
