namespace Cumba.Core.Agents;

/// <summary>
/// Which terminal tab a session runs in. Claude Code writes the session's title into the tab
/// title (after a spinner or a mark), so a tab whose name holds the title is the session's.
/// Only a match with exactly one tab counts: two tabs with the same title, or a title too
/// short to tell tabs apart, leave the tab as it is and only the window comes forward.
/// </summary>
public static class TerminalTabs
{
    private const int ShortestTitle = 3;

    /// <summary>The index of the session's tab among <paramref name="tabNames"/>, or -1.</summary>
    public static int Pick(IReadOnlyList<string?> tabNames, string? title)
    {
        var wanted = title?.Trim();
        if (wanted is null || wanted.Length < ShortestTitle)
        {
            return -1;
        }
        var found = -1;
        for (var i = 0; i < tabNames.Count; i++)
        {
            if (tabNames[i] is { } name && name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase))
            {
                if (found >= 0)
                {
                    return -1;
                }
                found = i;
            }
        }
        return found;
    }
}
