using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Agents;

/// <summary>
/// Claude Code's AskUserQuestion in the notch: one question at a time with its options. A single
/// choice moves on with a click; several choices take a Next or Send. Answers go back only once
/// every question has one, and In Terminal is always there.
///
/// Safety, as on the Mac: options stay off for a moment after each question appears, so a click
/// aimed elsewhere can't answer it. A question with hidden characters gets no options.
/// </summary>
internal sealed class QuestionCardView : Grid
{
    private readonly PermissionRequest request;
    private readonly PanelLook look;
    private readonly Localizer strings;
    private readonly Action<AgentDecision> answer;
    private readonly bool compact;
    private readonly RequestHeader header;
    private readonly Grid body = new();
    private readonly DispatcherQueueTimer arming;
    private readonly Dictionary<int, HashSet<int>> picked = [];
    private readonly List<OptionRow> rows = [];
    private ScrollViewer? options;
    private CardButton? next;
    private int index;
    private bool isArmed;

    public QuestionCardView(PermissionRequest request, int waiting, PanelLook look, Localizer strings, Action<AgentDecision> answer, bool compact)
    {
        this.request = request;
        this.look = look;
        this.strings = strings;
        this.answer = answer;
        this.compact = compact;
        // Rows instead of stacks: when the panel is short the options give up their height (and
        // scroll), so the buttons always stay in view.
        RowSpacing = compact ? 4 : 6;
        body.RowSpacing = RowSpacing;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        header = new RequestHeader(request, look, strings);
        header.SetWaiting(waiting);
        Children.Add(header);
        SetRow(body, 1);
        Children.Add(body);
        arming = DispatcherQueue.CreateTimer();
        arming.IsRepeating = false;
        arming.Interval = AgentRequestCard.ArmingDelay;
        arming.Tick += (_, _) =>
        {
            isArmed = true;
            UpdateButtons();
        };
        Show(0);
    }

    private AgentQuestion Question => request.Questions[Math.Min(index, request.Questions.Count - 1)];

    private bool CanAnswer => request.CanAllow && !Question.IsSuspicious;

    private bool IsLast => index == request.Questions.Count - 1;

    public void SetWaiting(int waiting) => header.SetWaiting(waiting);

    public void Rearm()
    {
        isArmed = false;
        arming.Stop();
        arming.Start();
        UpdateButtons();
    }

    /// <summary>Shows question <paramref name="number"/>; its options wait the safety delay.</summary>
    private void Show(int number)
    {
        index = number;
        header.SetStep(index, request.Questions.Count);
        body.Children.Clear();
        body.RowDefinitions.Clear();
        rows.Clear();
        options = null;
        next = null;
        var purple = AgentUi.Brush(ThemeLook.SystemPurple);

        var text = AgentUi.Text(look, PanelLook.Caption, weight: FontWeights.SemiBold, lines: 3);
        text.Text = Question.ShownQuestion;
        body.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentGlyphs.Question, look.Size(PanelLook.Caption), purple), text));

        if (CanAnswer)
        {
            var list = new StackPanel { Spacing = 3 };
            for (var i = 0; i < Question.Options.Count; i++)
            {
                var option = i;
                var row = new OptionRow(Question.Options[i], Question.MultiSelect, look);
                row.Click += () => Pick(option);
                rows.Add(row);
                list.Children.Add(row);
            }
            options = new ScrollViewer
            {
                Content = list,
                MaxHeight = compact ? 66 : 110,
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            body.Children.Add(options);
        }
        else
        {
            var warning = AgentUi.Text(look, PanelLook.Caption, AgentUi.Brush(ThemeLook.SystemOrange), lines: 4);
            warning.Text = strings["This question has hidden characters or is too long to show safely. Answer it in the terminal."];
            body.Children.Add(AgentUi.Labeled(AgentUi.Icon(AgentGlyphs.Failed, look.Size(PanelLook.Caption), AgentUi.Brush(ThemeLook.SystemOrange)), warning));
        }

        var buttons = new WrapRow();
        if (CanAnswer && Question.MultiSelect)
        {
            next = new CardButton(strings[IsLast ? "Send" : "Next"], look, ThemeLook.SystemPurple);
            next.Click += Next;
            buttons.Children.Add(next);
        }
        if (index > 0)
        {
            var back = new CardButton(strings["Back"], look);
            back.Click += () => Show(index - 1);
            buttons.Children.Add(back);
        }
        var inTerminal = new CardButton(strings["In Terminal"], look) { Tip = strings["Answer in Claude Code instead"] };
        inTerminal.Click += () => answer(AgentDecision.AskInTerminal);
        buttons.Children.Add(inTerminal);
        body.Children.Add(buttons);
        for (var i = 0; i < body.Children.Count; i++)
        {
            var isOptions = ReferenceEquals(body.Children[i], options);
            body.RowDefinitions.Add(new RowDefinition { Height = isOptions ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            SetRow((FrameworkElement)body.Children[i], i);
            if (isOptions)
            {
                options!.VerticalAlignment = VerticalAlignment.Top;
            }
        }

        ShowPicked();
        Rearm();
    }

    private void Pick(int option)
    {
        if (!isArmed)
        {
            return;
        }
        if (!picked.TryGetValue(index, out var chosen))
        {
            chosen = [];
            picked[index] = chosen;
        }
        if (Question.MultiSelect)
        {
            if (!chosen.Remove(option))
            {
                chosen.Add(option);
            }
            ShowPicked();
            UpdateButtons();
        }
        else
        {
            chosen.Clear();
            chosen.Add(option);
            ShowPicked();
            Next();
        }
    }

    /// <summary>To the next question, or every answer back to the agent after the last one.</summary>
    private void Next()
    {
        if (!IsLast)
        {
            Show(index + 1);
            return;
        }
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var number = 0; number < request.Questions.Count; number++)
        {
            var question = request.Questions[number];
            if (question.Answer(picked.GetValueOrDefault(number) ?? new HashSet<int>()) is not { } text)
            {
                Show(number);
                return;
            }
            answers[question.Question] = text;
        }
        answer(AgentDecision.WithAnswers(answers));
    }

    private void ShowPicked()
    {
        var chosen = picked.GetValueOrDefault(index);
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].SetPicked(chosen?.Contains(i) == true);
        }
    }

    private void UpdateButtons()
    {
        if (options is not null)
        {
            options.IsHitTestVisible = isArmed;
            options.Opacity = isArmed ? 1 : 0.5;
        }
        if (next is not null)
        {
            next.IsActive = isArmed && picked.GetValueOrDefault(index)?.Count > 0;
        }
    }
}

/// <summary>One option of a question: a radio or check mark, its label and its description; tinted once picked.</summary>
internal sealed partial class OptionRow : Pressable
{
    private readonly bool multiSelect;
    private readonly Border back = new() { CornerRadius = new CornerRadius(6) };
    private readonly FontIcon mark;
    private readonly PanelLook look;
    private bool isPicked;

    public OptionRow(AgentQuestionOption option, bool multiSelect, PanelLook look)
    {
        this.multiSelect = multiSelect;
        this.look = look;
        mark = (FontIcon)AgentUi.Icon(AgentGlyphs.RadioOff, look.Size(PanelLook.Caption), look.Secondary);
        var texts = new StackPanel { Spacing = 1 };
        var label = AgentUi.Text(look, PanelLook.Caption, weight: FontWeights.Medium, lines: 2);
        label.Text = option.ShownLabel;
        texts.Children.Add(label);
        if (option.ShownDetail is { } detail)
        {
            var description = AgentUi.Text(look, PanelLook.Caption, look.Secondary, lines: 2);
            description.Text = detail;
            texts.Children.Add(description);
        }
        var row = AgentUi.Labeled(mark, texts, spacing: 6);
        row.Margin = new Thickness(6, 3, 6, 3);
        Children.Add(back);
        Children.Add(row);
        AutomationProperties.SetName(this, option.ShownLabel);
        SetPicked(false);
    }

    public void SetPicked(bool picked)
    {
        isPicked = picked;
        mark.Glyph = multiSelect
            ? picked ? AgentGlyphs.Checked : AgentGlyphs.Unchecked
            : picked ? AgentGlyphs.RadioOn : AgentGlyphs.RadioOff;
        mark.Foreground = picked ? AgentUi.Brush(ThemeLook.SystemPurple) : look.Secondary;
        ShowState();
    }

    /// <summary>A radio button, or a check box when several can be picked.</summary>
    protected override PanelRole Role => multiSelect ? PanelRole.Toggle : PanelRole.Choice;

    protected override bool IsOn => isPicked;

    protected override void ShowState()
    {
        var opacity = isPicked ? 0.22 : IsPressed ? 0.16 : IsHovered ? 0.1 : 0.06;
        back.Background = isPicked ? AgentUi.Brush(ThemeLook.SystemPurple, opacity) : PanelLook.White(opacity);
    }
}
