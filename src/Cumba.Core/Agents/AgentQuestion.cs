using System.Text.Json;

namespace Cumba.Core.Agents;

/// <summary>One option of a question: its label exactly as received (the answer uses it) and its text for the screen.</summary>
public sealed record AgentQuestionOption(string Label, string ShownLabel, string? ShownDetail);

/// <summary>
/// One question of Claude Code's AskUserQuestion tool, as the notch offers it. <see cref="Question"/>
/// and the option labels stay exactly as received, since the answer is keyed by them; the
/// shown fields are escaped (<see cref="SafeText"/>) for the screen.
/// </summary>
public sealed record AgentQuestion(
    string Question, string ShownQuestion, string? ShownHeader, IReadOnlyList<AgentQuestionOption> Options, bool MultiSelect,
    bool IsSuspicious)
{
    /// <summary>The questions in an AskUserQuestion input, or null when one has no question or options.</summary>
    public static IReadOnlyList<AgentQuestion>? Parse(JsonElement? input)
    {
        if (HookJson.Property(input, "questions") is not { ValueKind: JsonValueKind.Array } items
            || items.GetArrayLength() is 0 or > 8)
        {
            return null;
        }
        var questions = new List<AgentQuestion>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || HookJson.String(item, "question") is not { Length: > 0 } question
                || HookJson.Property(item, "options") is not { ValueKind: JsonValueKind.Array } rawOptions
                || rawOptions.GetArrayLength() is < 1 or > 12)
            {
                return null;
            }
            var suspicious = false;
            string Safe(string text)
            {
                var checkedText = new SafeText(text);
                suspicious |= checkedText.IsSuspicious;
                return checkedText.Text;
            }
            var options = new List<AgentQuestionOption>();
            foreach (var raw in rawOptions.EnumerateArray())
            {
                if (raw.ValueKind != JsonValueKind.Object || HookJson.String(raw, "label") is not { Length: > 0 } label)
                {
                    return null;
                }
                var detail = HookJson.String(raw, "description") is { Length: > 0 } d ? d : null;
                options.Add(new AgentQuestionOption(label, Safe(label), detail is null ? null : Safe(detail)));
            }
            // Two options with one label couldn't be told apart in the answer.
            if (options.Select(o => o.Label).Distinct(StringComparer.Ordinal).Count() != options.Count)
            {
                return null;
            }
            var header = HookJson.String(item, "header") is { Length: > 0 } h ? h : null;
            var multi = HookJson.Property(item, "multiSelect") is { ValueKind: JsonValueKind.True };
            var shownQuestion = Safe(question);
            var shownHeader = header is null ? null : Safe(header);
            questions.Add(new AgentQuestion(question, shownQuestion, shownHeader, options, multi, suspicious));
        }
        // Answers are keyed by the question's text, so each must be unique.
        if (questions.Select(q => q.Question).Distinct(StringComparer.Ordinal).Count() != questions.Count)
        {
            return null;
        }
        return questions;
    }

    /// <summary>The agent's answer format: the chosen labels, several joined with ", ", in option order.</summary>
    public string? Answer(IReadOnlySet<int> picked)
    {
        var labels = Options.Select((o, i) => (o, i)).Where(p => picked.Contains(p.i)).Select(p => p.o.Label).ToList();
        if (labels.Count == 0 || (!MultiSelect && labels.Count != 1))
        {
            return null;
        }
        return string.Join(", ", labels);
    }
}

/// <summary>
/// Which permission requests can be allowed from the notch. Allow in the notch is the same as
/// Allow in the agent: the tool runs right away. Deny and In Terminal are always offered.
/// Saved under the Mac's key "notchApprovals" as "all", "exceptShell" or "never".
/// </summary>
public enum NotchApprovals
{
    All,
    ExceptShell,
    Never,
}

public static class NotchApprovalsRules
{
    public const string SettingsKey = "notchApprovals";

    /// <summary>The Mac's default since November 2026.</summary>
    public const NotchApprovals Default = NotchApprovals.ExceptShell;

    public static bool Allows(this NotchApprovals approvals, string toolName) => approvals switch
    {
        NotchApprovals.All => true,
        NotchApprovals.ExceptShell => !AgentStep.ShellTools.Contains(toolName),
        _ => false,
    };

    public static NotchApprovals Parse(string? raw) => raw switch
    {
        "all" => NotchApprovals.All,
        "exceptShell" => NotchApprovals.ExceptShell,
        "never" => NotchApprovals.Never,
        _ => Default,
    };

    public static string RawValue(this NotchApprovals approvals) => approvals switch
    {
        NotchApprovals.All => "all",
        NotchApprovals.Never => "never",
        _ => "exceptShell",
    };
}
