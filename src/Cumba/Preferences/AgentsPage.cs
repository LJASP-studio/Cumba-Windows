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

    private readonly Dictionary<AgentKind, HookFileState> states = [];
    private const string StatusLinePart = "status-line";

    /// <summary>What the last change said, by agent key or <see cref="StatusLinePart"/>.</summary>
    private readonly Dictionary<string, string> messages = [];
    private HookStatus? statusLine;
    private bool statusLineKnown;
    private bool reviewing;

    protected override ModelChange Watches => ModelChange.None;

    protected override void Build(StackPanel column)
    {
        foreach (var agent in new[] { AgentKind.Claude, AgentKind.Codex })
        {
            column.Children.Add(SettingsUi.Section(agent == AgentKind.Claude ? "Claude Code" : "Codex"));
            column.Children.Add(SettingsUi.Stack([.. HookCards(agent)]));
            if (agent == AgentKind.Claude)
            {
                column.Children.Add(SettingsUi.Section(L("Context and Limits")));
                column.Children.Add(SettingsUi.Stack([.. StatusLineCards()]));
            }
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
        var known = states.TryGetValue(agent, out var state);
        var status = state.Status;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Button($"install-{agent.Key()}", L(status == HookStatus.Outdated ? "Update…" : "Install…"),
            status is HookStatus.NotInstalled or HookStatus.Outdated, () => _ = ReviewAsync(agent, install: true)));
        buttons.Children.Add(Button($"remove-{agent.Key()}", L("Remove…"),
            status is HookStatus.Installed or HookStatus.Outdated, () => _ = ReviewAsync(agent, install: false)));
        yield return SettingsUi.Card(L("Status"), buttons, StatusText(agent, known ? status : null, known));
        if (agent == AgentKind.Claude)
        {
            // One pipe serves both agents.
            yield return SettingsUi.Card(L("win-agents-pipe"), PipeText());
        }
        if (state.Disabled)
        {
            yield return Warning(L("disableAllHooks is on in settings.json, so Claude Code ignores every hook."));
        }
        if (agent == AgentKind.Codex)
        {
            yield return Note(L("Codex runs new hooks only after you trust them: after installing, run /hooks in Codex once and trust Cumba's hooks."));
        }
        yield return Note(L(agent == AgentKind.Claude ? "win-agents-claude-about" : "win-agents-codex-about"));
        if (messages.TryGetValue(agent.Key(), out var message))
        {
            yield return Note(message);
        }
        if (agent == AgentKind.Codex)
        {
            yield return SetUpByHand();
        }
    }

    /// <summary>The Mac's Context and Limits: the status line bridge, reviewed like the hooks.</summary>
    private IEnumerable<UIElement> StatusLineCards()
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Button($"install-{StatusLinePart}", L(statusLine == HookStatus.Outdated ? "Update…" : "Install…"),
            statusLine is HookStatus.NotInstalled or HookStatus.Outdated, () => _ = ReviewAsync(AgentKind.Claude, install: true, statusLine: true)));
        buttons.Children.Add(Button($"remove-{StatusLinePart}", L("Remove…"),
            statusLine is HookStatus.Installed or HookStatus.Outdated, () => _ = ReviewAsync(AgentKind.Claude, install: false, statusLine: true)));
        yield return SettingsUi.Card(L("Status line"), buttons, StatusText(AgentKind.Claude, statusLineKnown ? statusLine : null, statusLineKnown));
        yield return Note(L("Claude Code tells only its status line how full the context is and how much of your plan's limits you've used. Installing adds a small command to the status line that passes these to Cumba and then runs your own status line command, so it looks as before. Terminal sessions only; limits show for Claude subscriptions."));
        if (messages.TryGetValue(StatusLinePart, out var message))
        {
            yield return Note(message);
        }
    }

    private string StatusText(AgentKind agent, HookStatus? status, bool known) => status switch
    {
        HookStatus.Installed => L("Installed"),
        HookStatus.Outdated => L("win-agents-outdated"),
        HookStatus.NotInstalled => L("Not installed"),
        _ when known => Model.Strings.Format("%@ isn't valid JSON. Fix it first; nothing was changed.", Path.GetFileName(HookFiles.FilePath(agent))),
        _ => "—",
    };

    private TextBlock PipeText()
    {
        var state = AgentHub.Shared?.State ?? PipeState.Stopped;
        var text = SettingsUi.Secondary(state switch
        {
            PipeState.Listening => L("Listening"),
            PipeState.InUse => L("win-agents-pipe-in-use"),
            PipeState.Failed => L("win-agents-pipe-failed"),
            _ => L("Stopped"),
        });
        text.TextWrapping = TextWrapping.Wrap;
        text.MaxWidth = 320;
        if (state is PipeState.InUse or PipeState.Failed)
        {
            text.Foreground = WarningBrush;
        }
        return text;
    }

    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush WarningBrush = new(Windows.UI.Color.FromArgb(255, 0xF7, 0x63, 0x0C));

    /// <summary>A warning line with the Mac's triangle, in the orange Windows uses for warnings.</summary>
    private static StackPanel Warning(string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(1, 2, 0, 2) };
        row.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 14, Foreground = WarningBrush });
        row.Children.Add(new TextBlock { Text = text, Foreground = WarningBrush, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 });
        return row;
    }

    /// <summary>The Mac's "Set up by hand": a short text next to Cumba.exe, opened in the text editor.</summary>
    private HyperlinkButton SetUpByHand()
    {
        var link = new HyperlinkButton { Content = L("Set up by hand"), Padding = new Thickness(1, 2, 1, 2) };
        AutomationProperties.SetAutomationId(link, "hooks-by-hand");
        link.Click += (_, _) =>
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", "hooks-by-hand.txt");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e)
            {
                Log.Write($"hooks by hand not opened: {e.GetType().Name}");
            }
        };
        return link;
    }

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
        if (AgentHub.Shared is { } hub)
        {
            hub.StateChanged -= OnPipeChanged;
            hub.StateChanged += OnPipeChanged;
        }
        _ = RefreshAsync();
    }

    public override void OnHidden()
    {
        base.OnHidden();
        if (AgentHub.Shared is { } hub)
        {
            hub.StateChanged -= OnPipeChanged;
        }
    }

    private void OnPipeChanged()
    {
        if (!reviewing)
        {
            Rebuild();
        }
    }

    private async Task RefreshAsync(string? focus = null)
    {
        foreach (var agent in new[] { AgentKind.Claude, AgentKind.Codex })
        {
            states[agent] = await HookFiles.StateAsync(agent);
        }
        statusLine = await HookFiles.StatusLineStatusAsync();
        statusLineKnown = true;
        // As on the Mac: the pipe runs while either agent has Cumba's hooks.
        AgentHub.Shared?.SetHooksInstalled(states.Values.Any(s => s.Status is HookStatus.Installed or HookStatus.Outdated));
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
