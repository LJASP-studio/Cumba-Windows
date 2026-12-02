using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Cumba.Agents;

/// <summary>A session's state in words, as a symbol, and as the list's dot color.</summary>
internal static class AgentStatus
{
    public static string Text(AgentSession session, Localizer strings) => session.State switch
    {
        SessionState.Working => session.Step ?? AgentStep.Thinking(strings),
        SessionState.WaitingPermission => strings["Waiting for permission"],
        SessionState.WaitingInput => strings["Waiting for you"],
        SessionState.Done => strings["Done"],
        SessionState.Failed => strings.Format("Error: %@", session.Error ?? "unknown"),
        SessionState.Stopped => strings["Stopped"],
        _ => strings["Session ended"],
    };

    public static string Glyph(AgentSession session) => session.State switch
    {
        SessionState.Working => AgentGlyphs.Working,
        SessionState.WaitingPermission => AgentGlyphs.Permission,
        SessionState.WaitingInput => AgentGlyphs.Waiting,
        SessionState.Done => AgentGlyphs.Done,
        SessionState.Failed => AgentGlyphs.Failed,
        _ => AgentGlyphs.Stopped,
    };

    /// <summary>Waiting yellow, working in the agent's color, done green, an error red, the rest grey.</summary>
    public static Brush Dot(AgentSession session, PanelLook look) => session.State switch
    {
        SessionState.WaitingPermission or SessionState.WaitingInput => AgentUi.Brush(AgentUi.Yellow),
        SessionState.Working => AgentUi.Brush(session.Agent),
        SessionState.Done => AgentUi.Brush(ThemeLook.SystemGreen),
        SessionState.Failed => AgentUi.Brush(ThemeLook.SystemRed),
        _ => look.Secondary,
    };
}

/// <summary>
/// Every session on a row of its own: a dot for its state, its title, what it's doing and its
/// project. Sessions waiting for you come first; a click opens one.
/// </summary>
internal sealed class AgentSessionList : Grid
{
    public AgentSessionList(IReadOnlyList<AgentSession> sessions, PanelLook look, Localizer strings, Action<AgentSession> open)
    {
        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Children.Add(scroller);
        var rows = new StackPanel { Spacing = 2 };
        // The agent's mark only tells rows apart when both agents are in the list.
        var showsAgent = sessions.Select(s => s.Agent).Distinct().Count() > 1;
        foreach (var session in AgentPanelState.Listed(sessions))
        {
            var row = new AgentSessionRow(session, showsAgent, look, strings);
            row.Click += () => open(session);
            rows.Children.Add(row);
        }
        scroller.Content = rows;
    }
}

internal sealed partial class AgentSessionRow : Pressable
{
    private readonly Border back = new() { CornerRadius = new CornerRadius(8) };

    public AgentSessionRow(AgentSession session, bool showsAgent, PanelLook look, Localizer strings)
    {
        var row = new Grid { ColumnSpacing = 8, Margin = new Thickness(8, 4, 8, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = AgentStatus.Dot(session, look), VerticalAlignment = VerticalAlignment.Center });
        var texts = new StackPanel { Spacing = 1 };
        var title = AgentUi.Text(look, PanelLook.Callout, weight: FontWeights.Medium);
        title.Text = session.DisplayTitle;
        var status = AgentUi.Text(look, PanelLook.Caption, look.Secondary);
        status.Text = $"{AgentStatus.Text(session, strings)} · {session.Project}";
        texts.Children.Add(title);
        texts.Children.Add(status);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        if (showsAgent)
        {
            var glyph = new AgentGlyph(session.Agent, 12) { Opacity = 0.8 };
            Grid.SetColumn(glyph, 2);
            row.Children.Add(glyph);
        }
        Children.Add(back);
        Children.Add(row);
        back.BackgroundTransition = new BrushTransition { Duration = TimeSpan.FromMilliseconds(150) };
        AutomationProperties.SetName(this, $"{title.Text}, {status.Text}");
        ShowState();
    }

    protected override void ShowState() =>
        back.Background = IsPressed ? PanelLook.White(0.12) : IsHovered ? PanelLook.White(0.08) : PanelLook.Clear;
}
