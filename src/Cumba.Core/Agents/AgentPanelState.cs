using System.Globalization;
using Cumba.Core.Localization;

namespace Cumba.Core.Agents;

public enum AgentPage
{
    /// <summary>What the session is doing and its last answer, or the list of sessions.</summary>
    Progress,
    /// <summary>How full its context window is, and the account's limits.</summary>
    Usage,
}

/// <summary>
/// What the AI Agents widget shows: which session, which page, and whether the list or a
/// whole answer is open. The widget keeps it while it lives.
/// </summary>
public sealed class AgentPanelState
{
    /// <summary>Widest the answer bubble gets beside the status in a tab of its own.</summary>
    public const double BubbleWidth = 260;
    /// <summary>Rows the list shows before it scrolls.</summary>
    public const int VisibleRows = 5;

    public AgentPage Page { get; set; } = AgentPage.Progress;
    /// <summary>A session picked from the list or with "+N"; null follows the busiest one.</summary>
    public string? PickedSessionId { get; set; }
    /// <summary>False while a session picked from the list is open.</summary>
    public bool ShowsList { get; set; } = true;
    /// <summary>An answer opened in full; keyed by its text too, so the next answer starts closed.</summary>
    public (string SessionId, string Detail)? Expanded { get; set; }

    /// <summary>About how many characters fill the bubble's lines.</summary>
    public static int PreviewLimit(bool detailed) => detailed ? 280 : 120;

    public static int LineLimit(bool detailed) => detailed ? 6 : 4;

    public AgentSession? Session(IReadOnlyList<AgentSession> sessions) =>
        sessions.FirstOrDefault(s => s.Id == PickedSessionId)
        ?? sessions.FirstOrDefault(s => s.IsActive)
        ?? sessions.FirstOrDefault();

    /// <summary>True when the list of sessions stands where one session's progress would be.</summary>
    public bool IsListShown(IReadOnlyList<AgentSession> sessions, bool showsSessionList) =>
        showsSessionList && sessions.Count > 1 && ShowsList && Page == AgentPage.Progress;

    public bool IsExpanded(AgentSession session) => Expanded == (session.Id, session.Detail ?? "");

    public void ToggleExpanded(AgentSession session) =>
        Expanded = IsExpanded(session) ? null : (session.Id, session.Detail ?? "");

    /// <summary>The next session after the shown one, round to the first; null with fewer than two.</summary>
    public string? NextSessionId(IReadOnlyList<AgentSession> sessions)
    {
        if (sessions.Count < 2)
        {
            return null;
        }
        var shown = Session(sessions)?.Id;
        var index = Math.Max(0, sessions.ToList().FindIndex(s => s.Id == shown));
        return sessions[(index + 1) % sessions.Count].Id;
    }

    /// <summary>Sessions waiting for the user first, then working ones, then the rest; newest first in each.</summary>
    public static IReadOnlyList<AgentSession> Listed(IEnumerable<AgentSession> sessions) =>
        sessions.OrderBy(s => s.IsWaiting ? 0 : s.IsActive ? 1 : 2).ThenByDescending(s => s.UpdatedAt).ToList();
}

/// <summary>"5 h 34% · Week 12%": each usage window with how much of it is used.</summary>
public static class AgentLimitText
{
    public static string Line(IEnumerable<UsageLimit> limits, Localizer strings) =>
        string.Join(" · ", limits.Select(l => $"{Window(l.WindowMinutes, strings)} {Percent(l.UsedFraction, strings.Culture)}"));

    public static string Window(int? minutes, Localizer strings)
    {
        if (minutes is not { } m || m <= 0)
        {
            return strings["Limit"];
        }
        if (m == 7 * 24 * 60)
        {
            return strings["Week"];
        }
        if (m % (24 * 60) == 0)
        {
            return strings.Format("%lld d", m / (24 * 60));
        }
        if (m >= 60 && m % 60 == 0)
        {
            return strings.Format("%lld h", m / 60);
        }
        return strings.Format("%lld min", m);
    }

    /// <summary>A fraction as a whole percentage in the language's style: "34%", "%34", "34 %".</summary>
    public static string Percent(double fraction, CultureInfo culture) => fraction.ToString("P0", culture);
}
