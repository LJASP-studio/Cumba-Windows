using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Agents;

/// <summary>
/// The busiest session on two pages: Progress (what it's doing and its last answer) and Usage
/// (how full its context window is, and the limits Codex reports). Alone in its tab the answer
/// sits beside the status in a bubble. With several sessions, Progress lists them all and a click
/// opens one; with the list turned off in Settings, "+N" steps through them.
/// </summary>
internal sealed class AgentPanelView : Grid
{
    private readonly AgentService service;
    private readonly AgentPanelState state;
    private readonly PanelLook look;
    private readonly Localizer strings;
    private readonly bool detailed;
    private readonly Action changed;

    /// <param name="changed">The page, the session or an open answer changed; the widget draws again.</param>
    public AgentPanelView(AgentService service, AgentPanelState state, PanelLook look, Localizer strings, bool detailed, Action changed)
    {
        this.service = service;
        this.state = state;
        this.look = look;
        this.strings = strings;
        this.detailed = detailed;
        this.changed = changed;
        RowSpacing = 8;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(TopBar());
        var sessions = service.Sessions;
        FrameworkElement? content = null;
        if (state.IsListShown(sessions, service.ShowsSessionList))
        {
            content = new AgentSessionList(sessions, look, strings, session =>
            {
                state.PickedSessionId = session.Id;
                state.ShowsList = false;
                changed();
            });
        }
        else if (state.Session(sessions) is { } session)
        {
            content = state.Page == AgentPage.Progress ? Progress(session) : Usage(session);
        }
        if (content is not null)
        {
            SetRow(content, 1);
            Children.Add(content);
        }
    }

    private Grid TopBar()
    {
        var sessions = service.Sessions;
        var hasList = service.ShowsSessionList && sessions.Count > 1;
        var bar = new Grid { ColumnSpacing = 6 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = hasList ? SessionCount() : PageTitle();
        left.HorizontalAlignment = HorizontalAlignment.Left;
        bar.Children.Add(left);

        var others = sessions.Count - 1;
        if (!service.ShowsSessionList && others > 0)
        {
            var count = AgentUi.Text(look, PanelLook.Caption, look.Secondary, FontWeights.SemiBold);
            count.Text = strings.Format("+%lld", others);
            var next = new PanelButton(count, size: 24) { Label = strings["Show the next session"] };
            next.Click += () =>
            {
                state.PickedSessionId = state.NextSessionId(service.Sessions);
                changed();
            };
            SetColumn(next, 1);
            bar.Children.Add(next);
        }
        bar.Children.Add(PageButton(AgentPage.Progress, AgentGlyphs.Progress, strings["Progress"], column: 2));
        bar.Children.Add(PageButton(AgentPage.Usage, AgentGlyphs.Usage, strings["Usage"], column: 3));
        return bar;
    }

    private FrameworkElement PageTitle()
    {
        var progress = state.Page == AgentPage.Progress;
        var title = AgentUi.Text(look, PanelLook.Caption, look.Secondary);
        title.Text = strings[progress ? "Progress" : "Usage"];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        row.Children.Add(AgentUi.Icon(progress ? AgentGlyphs.Progress : AgentGlyphs.Usage, look.Size(PanelLook.Caption), look.Secondary));
        row.Children.Add(title);
        return row;
    }

    /// <summary>"5 sessions": a title over the list, and the way back to it from one session.</summary>
    private FrameworkElement SessionCount()
    {
        var shown = state.IsListShown(service.Sessions, service.ShowsSessionList);
        var text = AgentUi.Text(look, PanelLook.Caption, look.Secondary, shown ? null : FontWeights.Medium);
        text.Text = strings.Plural("%lld sessions", service.Sessions.Count);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(AgentUi.Icon(shown ? AgentGlyphs.Sessions : AgentGlyphs.Back, look.Size(PanelLook.Caption), look.Secondary));
        row.Children.Add(text);
        if (shown)
        {
            return row;
        }
        row.Margin = new Thickness(6, 0, 6, 0);
        var back = new PanelButton(row, size: 24) { Label = text.Text };
        back.Click += () =>
        {
            state.ShowsList = true;
            state.Page = AgentPage.Progress;
            changed();
        };
        return back;
    }

    private PanelButton PageButton(AgentPage page, string glyph, string label, int column)
    {
        var button = new PanelButton(AgentUi.Icon(glyph, look.Size(PanelLook.Callout), look.Foreground), size: 24)
        {
            Label = label,
            Role = PanelRole.Tab,
            IsSelected = state.Page == page,
        };
        button.Click += () =>
        {
            // Progress again goes back to the list.
            if (page == AgentPage.Progress && state.Page == AgentPage.Progress)
            {
                state.ShowsList = true;
            }
            state.Page = page;
            changed();
        };
        SetColumn(button, column);
        return button;
    }

    /// <summary>Name and title, what it's doing, where; and the last answer under it, or beside it alone in a tab.</summary>
    private Grid Progress(AgentSession session)
    {
        var color = AgentUi.Brush(session.Agent);
        var info = new StackPanel { Spacing = 6 };

        var nameRow = new Grid { ColumnSpacing = 6 };
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.Children.Add(new AgentGlyph(session.Agent, 16));
        var name = AgentUi.Text(look, PanelLook.Body, weight: FontWeights.SemiBold);
        name.Text = session.Agent.Name();
        name.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(name, 1);
        nameRow.Children.Add(name);
        if (session.Title is { } title)
        {
            var titled = AgentUi.Text(look, PanelLook.Callout, color, FontWeights.SemiBold);
            titled.Text = "• " + title;
            titled.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(titled, 2);
            nameRow.Children.Add(titled);
        }
        if (service.CanOpenTerminal(session))
        {
            var open = new PanelButton(AgentUi.Icon(AgentGlyphs.Open, look.Size(PanelLook.Caption), look.Secondary), size: 22) { Label = strings["Open"] };
            open.Click += () => service.OpenTerminal(session);
            SetColumn(open, 3);
            nameRow.Children.Add(open);
        }
        info.Children.Add(nameRow);

        var status = AgentUi.Text(look, PanelLook.Callout, weight: FontWeights.Medium);
        status.Text = AgentStatus.Text(session, strings);
        info.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentStatus.Glyph(session), look.Size(PanelLook.Callout), color), status));

        var place = AgentUi.Text(look, PanelLook.Caption, look.Secondary);
        place.Text = session.Place;
        info.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentGlyphs.Folder, look.Size(PanelLook.Caption), look.Secondary), place));

        var grid = new Grid();
        var hasDetail = !string.IsNullOrEmpty(session.Detail);
        if (!hasDetail)
        {
            grid.Children.Add(info);
            return grid;
        }
        var bubble = new AgentBubble(session, state, look, strings, detailed, changed);
        if (detailed)
        {
            grid.ColumnSpacing = 14;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = AgentPanelState.BubbleWidth });
            grid.Children.Add(info);
            bubble.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(bubble, 1);
            grid.Children.Add(bubble);
        }
        else
        {
            grid.RowSpacing = 6;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(info);
            SetRow(bubble, 1);
            grid.Children.Add(bubble);
        }
        return grid;
    }

    /// <summary>The context ring with the session's state, the context line and the limits.</summary>
    private Grid Usage(AgentSession session)
    {
        var context = session.ContextFraction is { } fraction
            ? strings.Format("%@ of the context window used", AgentLimitText.Percent(fraction, strings.Culture))
            : strings["Context use shows after the first answer."];
        var grid = new Grid { ColumnSpacing = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new ContextRing(session.Agent, session.ContextFraction, 64, context));
        var texts = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var name = AgentUi.Text(look, PanelLook.Body, weight: FontWeights.SemiBold);
        name.Text = session.Agent.Name();
        texts.Children.Add(name);
        var status = AgentUi.Text(look, PanelLook.Callout, AgentUi.Brush(session.Agent), FontWeights.Medium);
        status.Text = AgentStatus.Text(session, strings);
        texts.Children.Add(status);
        var contextLine = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 2);
        contextLine.Text = context;
        texts.Children.Add(contextLine);
        if (session.Limits.Count > 0)
        {
            var limits = AgentUi.Text(look, PanelLook.Caption, look.Secondary);
            limits.Text = strings.Format("Limits: %@", AgentLimitText.Line(session.Limits, strings));
            texts.Children.Add(limits);
        }
        SetColumn(texts, 1);
        grid.Children.Add(texts);
        return grid;
    }
}
