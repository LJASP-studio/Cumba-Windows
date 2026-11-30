using Cumba.Agents;
using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Agents page: Cumba's hooks in Claude Code's and Codex's settings (install,
/// update, remove, each shown as a change to review first) and what the notch may do with
/// their requests.
/// </summary>
internal sealed partial class AgentsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    public const string ApprovalsKey = "notchApprovals";
    public const string SessionListKey = "showsSessionList";
    public const string AnswersKey = "answersInNotch";

    private static readonly string[] Approvals = ["all", "exceptShell", "never"];

    private readonly Dictionary<AgentKind, HookStatus?> statuses = [];
    private readonly Dictionary<AgentKind, string> messages = [];
    private bool reviewing;

    protected override ModelChange Watches => ModelChange.None;

    protected override void Build(StackPanel column)
    {
        foreach (var agent in new[] { AgentKind.Claude, AgentKind.Codex })
        {
            column.Children.Add(SettingsUi.Section(agent == AgentKind.Claude ? "Claude Code" : "Codex"));
            column.Children.Add(SettingsUi.Stack([.. HookCards(agent)]));
        }

        var settings = Model.Settings;
        var approval = Array.IndexOf(Approvals, settings.GetText(ApprovalsKey) ?? "exceptShell");
        column.Children.Add(SettingsUi.Section(L("In the Notch")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Allow from the notch"),
                SettingsUi.Combo([L("All requests"), L("All except shell commands"), L("Never (only Deny and In Terminal)")], Math.Max(0, approval),
                    i => Edit(() => Model.Update(s => s.WithValue(ApprovalsKey, Approvals[i]), ModelChange.Widgets))),
                L("Allow in the notch is the same as Allow in Claude Code: the tool runs right away. Requests with hidden characters never get an Allow button.")),
            SettingsUi.Card(L("Show a list when several sessions run"), SettingsUi.Toggle(settings.GetFlag(SessionListKey, true),
                on => Edit(() => Model.Update(s => s.WithValue(SessionListKey, on), ModelChange.Widgets)))),
            SettingsUi.Card(L("Answer questions and plans in the notch"), SettingsUi.Toggle(settings.GetFlag(AnswersKey, true),
                on => Edit(() => Model.Update(s => s.WithValue(AnswersKey, on), ModelChange.Widgets))),
                L("Claude's questions show their choices in the notch, and a plan can be approved or sent back for changes there. Approving a plan doesn't change the permission mode."))));
    }

    private IEnumerable<UIElement> HookCards(AgentKind agent)
    {
        statuses.TryGetValue(agent, out var status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Button($"install-{agent.Key()}", L(status == HookStatus.Outdated ? "Update…" : "Install…"),
            status is HookStatus.NotInstalled or HookStatus.Outdated, () => _ = ReviewAsync(agent, install: true)));
        buttons.Children.Add(Button($"remove-{agent.Key()}", L("Remove…"),
            status is HookStatus.Installed or HookStatus.Outdated, () => _ = ReviewAsync(agent, install: false)));
        yield return SettingsUi.Card(L("Status"), buttons, StatusText(agent, status));
        if (agent == AgentKind.Codex)
        {
            yield return Note(L("Codex runs new hooks only after you trust them: after installing, run /hooks in Codex once and trust Cumba's hooks."));
        }
        yield return Note(L(agent == AgentKind.Claude ? "win-agents-claude-about" : "win-agents-codex-about"));
        if (messages.TryGetValue(agent, out var message))
        {
            yield return Note(message);
        }
    }

    private string StatusText(AgentKind agent, HookStatus? status) => status switch
    {
        HookStatus.Installed => L("Installed"),
        HookStatus.Outdated => L("win-agents-outdated"),
        HookStatus.NotInstalled => L("Not installed"),
        _ when statuses.ContainsKey(agent) => Model.Strings.Format("%@ isn't valid JSON. Fix it first; nothing was changed.", Path.GetFileName(HookFiles.FilePath(agent))),
        _ => "—",
    };

    private static TextBlock Note(string text)
    {
        var note = SettingsUi.Secondary(text);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(1, 2, 0, 2);
        return note;
    }

    private static Button Button(string id, string text, bool enabled, Action click)
    {
        var button = new Button { Content = text, IsEnabled = enabled };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    public override void OnShown()
    {
        base.OnShown();
        _ = RefreshAsync();
    }

    private async Task RefreshAsync(string? focus = null)
    {
        foreach (var agent in new[] { AgentKind.Claude, AgentKind.Codex })
        {
            statuses[agent] = await HookFiles.StatusAsync(agent);
        }
        if (focus is null)
        {
            Rebuild();
        }
        else
        {
            RebuildFocusing(focus);
        }
    }
}
