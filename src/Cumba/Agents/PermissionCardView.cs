using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Agents;

/// <summary>
/// A permission request or a plan with Allow (Approve), Deny (Keep Planning) and In Terminal.
/// It says which session asks, what it wants in plain words and, when the agent gave one, its
/// own note on why; the full request always stays under them, since a note can mislead.
///
/// Safety, as on the Mac: the full request is shown escaped (SafeText). The buttons stay off for
/// a moment whenever a new request appears, so a click aimed at something else or a double
/// click can't approve it unseen. When the request is longer than its box, Allow waits until the
/// end has been scrolled into view, and until the box has measured it. Suspicious requests and
/// tools Settings exclude get no Allow button at all.
/// </summary>
internal sealed class PermissionCardView : Grid
{
    private readonly PermissionRequest request;
    private readonly PanelLook look;
    private readonly Localizer strings;
    private readonly RequestHeader header;
    private readonly ScrollViewer box;
    private readonly Grid hint = new();
    private readonly CardButton? allow;
    private readonly CardButton deny;
    private readonly CardButton inTerminal;
    private readonly DispatcherQueueTimer arming;
    private bool isArmed;
    private bool isMeasured;
    private bool overflows;
    private bool hasSeenEnd;
    /// <summary>Which line shows under the box: 0 none, 1 suspicious, 2 turned off, 3 scroll to the end.</summary>
    private int shownHint = -1;

    public PermissionCardView(PermissionRequest request, int waiting, PanelLook look, Localizer strings, Action<AgentDecision> answer, bool compact)
    {
        this.request = request;
        this.look = look;
        this.strings = strings;
        RowSpacing = compact ? 4 : 6;
        var isPlan = request.Kind == RequestKind.Plan;

        header = new RequestHeader(request, look, strings);
        header.SetWaiting(waiting);
        Children.Add(header);

        var headline = AgentUi.Text(look, PanelLook.Caption, weight: FontWeights.SemiBold, lines: 3);
        headline.Text = request.Headline.Length == 0 ? request.ToolName : request.Headline;
        var icon = AgentUi.Icon(isPlan ? AgentGlyphs.Progress : AgentGlyphs.Permission, look.Size(PanelLook.Caption),
            AgentUi.Brush(isPlan ? ThemeLook.SystemBlue : ThemeLook.SystemOrange));
        Children.Add(AgentUi.Labeled(icon, headline));

        if (request.Note is { } note)
        {
            var noteText = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 2);
            noteText.Text = note;
            Children.Add(noteText);
        }

        var detail = new TextBlock
        {
            Text = request.Detail,
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = isPlan ? look.Font ?? Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily : AgentUi.Mono,
            Foreground = look.Foreground,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };
        box = new ScrollViewer
        {
            Content = detail,
            MaxHeight = compact ? 44 : 64,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        box.ViewChanged += (_, _) => MeasureBox();
        box.SizeChanged += (_, _) => MeasureBox();
        box.RegisterPropertyChangedCallback(ScrollViewer.ScrollableHeightProperty, (_, _) => MeasureBox());
        Children.Add(new Border
        {
            Child = box,
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(6),
            Background = AgentUi.Brush(new HexColor(0, 0, 0), 0.25),
        });

        var buttons = new WrapRow();
        if (request.CanAllow)
        {
            allow = new CardButton(strings[isPlan ? "Approve" : "Allow"], look, ThemeLook.SystemGreen);
            allow.Click += () => answer(AgentDecision.Allow);
            buttons.Children.Add(allow);
        }
        deny = new CardButton(strings[isPlan ? "Keep Planning" : "Deny"], look);
        deny.Click += () => answer(AgentDecision.Deny);
        buttons.Children.Add(deny);
        inTerminal = new CardButton(strings["In Terminal"], look) { Tip = strings["Answer in Claude Code instead"] };
        inTerminal.Click += () => answer(AgentDecision.AskInTerminal);
        buttons.Children.Add(inTerminal);
        if (compact)
        {
            Children.Add(hint);
            Children.Add(buttons);
        }
        else
        {
            // In the wide banner the hint sits beside the buttons, so the request keeps that line:
            // the panel doesn't grow for a card here as it does on the Mac.
            var footer = new Grid { ColumnSpacing = 12 };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.Children.Add(buttons);
            hint.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hint, 1);
            footer.Children.Add(hint);
            Children.Add(footer);
        }

        // Rows instead of a stack: when the panel is short the detail box gives up its height
        // (and scrolls), so the buttons always stay in view.
        for (var i = 0; i < Children.Count; i++)
        {
            var isBox = Children[i] is Border { Child: ScrollViewer } border && border.Child == box;
            RowDefinitions.Add(new RowDefinition { Height = isBox ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            SetRow((FrameworkElement)Children[i], i);
            if (isBox)
            {
                ((FrameworkElement)Children[i]).VerticalAlignment = VerticalAlignment.Top;
            }
        }

        arming = DispatcherQueue.CreateTimer();
        arming.IsRepeating = false;
        arming.Interval = AgentRequestCard.ArmingDelay;
        arming.Tick += (_, _) =>
        {
            isArmed = true;
            Update();
        };
        Rearm();
    }

    public void SetWaiting(int waiting) => header.SetWaiting(waiting);

    public void Rearm()
    {
        isArmed = false;
        arming.Stop();
        arming.Start();
        Update();
    }

    /// <summary>Until the box has measured this request, Allow waits too.</summary>
    private bool MustScrollToEnd => !isMeasured || (overflows && !hasSeenEnd);

    /// <summary>Whether the request is longer than its box, and whether its end has been in view.</summary>
    private void MeasureBox()
    {
        if (box.ActualHeight <= 0)
        {
            return;
        }
        isMeasured = true;
        overflows = box.ScrollableHeight > 1;
        hasSeenEnd |= box.VerticalOffset >= box.ScrollableHeight - 1;
        Update();
    }

    private void Update()
    {
        deny.IsActive = isArmed;
        inTerminal.IsActive = isArmed;
        if (allow is not null)
        {
            allow.IsActive = isArmed && !MustScrollToEnd;
        }
        ShowHint();
    }

    private void ShowHint()
    {
        var kind = request.IsSuspicious ? 1 : !request.CanAllow ? 2 : isMeasured && MustScrollToEnd ? 3 : 0;
        if (kind == shownHint)
        {
            return;
        }
        shownHint = kind;
        hint.Children.Clear();
        var isPlan = request.Kind == RequestKind.Plan;
        switch (kind)
        {
            case 1:
                var warning = AgentUi.Text(look, PanelLook.Caption, AgentUi.Brush(ThemeLook.SystemOrange), lines: 4);
                warning.Text = strings["This request has hidden characters or is too long to show safely. Answer it in the terminal."];
                hint.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentGlyphs.Failed, look.Size(PanelLook.Caption), AgentUi.Brush(ThemeLook.SystemOrange)), warning));
                break;
            case 2:
                var off = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 3);
                off.Text = strings["Allowing this from the notch is turned off in Settings."];
                hint.Children.Add(off);
                break;
            case 3:
                var scroll = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 2);
                scroll.Text = strings[isPlan ? "Scroll to the end to approve it." : "Scroll to the end to allow it."];
                hint.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentGlyphs.Down, look.Size(PanelLook.Caption), look.Secondary), scroll));
                break;
        }
        hint.Visibility = kind == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
