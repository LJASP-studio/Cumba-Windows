using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Cumba.Widgets;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Agents;

/// <summary>
/// Claude Code and Codex sessions and the requests they wait on; the Mac's AI Agents widget.
/// Its kind keeps the Mac's first name ("claude-code") so saved layouts still find it. A waiting
/// request takes the whole widget; otherwise the sessions' progress and usage. It draws only
/// while the panel is open: events that come while it's shut are drawn when it opens.
/// </summary>
internal sealed class AgentsWidget : PanelWidget
{
    /// <summary>The Settings page the widget's Set Up button opens.</summary>
    public const string SettingsPage = "agents";

    private readonly WidgetContext context;
    private readonly AgentService service;
    private readonly Localizer strings;
    private readonly AgentPanelState state = new();
    private AgentRequestCard? card;
    private PanelLook? cardLook;
    private bool isDirty;

    public static WidgetInfo Info { get; } = new(
        "claude-code", "AI Agents", "What Claude Code and Codex are doing, and their permission requests", "terminal",
        WidgetRegistry.Rgb(0xBF, 0x5A, 0xF2), c => new AgentsWidget(c));

    public AgentsWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        service = context.Services.Get<AgentService>();
        service.Changed += OnChanged;
    }

    public override void Close() => service.Changed -= OnChanged;

    /// <summary>As the Mac's: a long session list or reply makes the panel taller, up to its limit.</summary>
    public override double? PreferredContentHeight(double width) => NaturalHeight(width);

    private void OnChanged()
    {
        if (!IsOnScreen)
        {
            isDirty = true;
            return;
        }
        Render();
        PreferredHeightMayHaveChanged();
    }

    protected override void OnScreenChanged()
    {
        if (!IsOnScreen)
        {
            return;
        }
        if (isDirty)
        {
            Render();
            // The panel sized itself for what was drawn before; a request that came while it
            // was shut may need more room (its note was cut off below).
            PreferredHeightMayHaveChanged();
        }
        // Back on screen: a waiting request's buttons wait their moment again.
        card?.Rearm();
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        isDirty = false;
        Children.Clear();
        var pending = service.Pending;
        if (pending.Count > 0)
        {
            var first = pending[0];
            if (card is null || card.Request.Id != first.Id || cardLook != look)
            {
                card = new AgentRequestCard(first, pending.Count - 1, look, strings, decision => service.Answer(first, decision), compact: true);
                cardLook = look;
            }
            else
            {
                card.SetWaiting(pending.Count - 1);
            }
            Children.Add(card);
            return;
        }
        card = null;
        cardLook = null;
        if (service.Sessions.Count == 0)
        {
            Children.Add(Empty(look));
            return;
        }
        Children.Add(new AgentPanelView(service, state, look, strings, IsDetailed, Render));
    }

    /// <summary>No sessions yet: what the widget is for, and a button to Settings to install the hooks.</summary>
    private StackPanel Empty(PanelLook look)
    {
        var purple = AgentUi.Brush(ThemeLook.SystemPurple);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        header.Children.Add(AgentUi.Icon(AgentGlyphs.Terminal, look.Size(PanelLook.Caption), purple));
        var title = AgentUi.Text(look, PanelLook.Caption, purple, FontWeights.SemiBold);
        title.Text = strings["AI Agents"];
        header.Children.Add(title);
        var text = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 4);
        text.Text = strings["No sessions yet. Claude Code and Codex show up here once their hooks are installed."];
        var setUp = new CardButton(strings["Set Up…"], look) { HorizontalAlignment = HorizontalAlignment.Left };
        setUp.Click += () => context.OpenSettings(SettingsPage);
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(header);
        panel.Children.Add(text);
        panel.Children.Add(setUp);
        return panel;
    }
}
