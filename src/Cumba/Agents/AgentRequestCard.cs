using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Agents;

/// <summary>
/// The card for whatever an agent waits on: a question gets its options, a plan or a permission
/// the Allow / Deny card. Shown in the AI Agents widget and as a banner in the panel when the
/// widget isn't in the visible tab. Keep one card per request: <see cref="SetWaiting"/> updates
/// the count without starting its safety delay again, and <see cref="Rearm"/> starts it again
/// when the card comes back on screen.
/// </summary>
internal sealed class AgentRequestCard : Grid
{
    /// <summary>Buttons stay off this long whenever a new request or question appears.</summary>
    public static readonly TimeSpan ArmingDelay = TimeSpan.FromMilliseconds(750);

    private readonly PermissionCardView? permission;
    private readonly QuestionCardView? question;

    /// <param name="waiting">Requests waiting behind this one.</param>
    /// <param name="answer">Called once with the user's decision.</param>
    /// <param name="compact">In a widget beside others: smaller boxes.</param>
    public AgentRequestCard(PermissionRequest request, int waiting, PanelLook look, Localizer strings, Action<AgentDecision> answer, bool compact = true)
    {
        Request = request;
        var answered = false;
        void AnswerOnce(AgentDecision decision)
        {
            if (answered)
            {
                return;
            }
            answered = true;
            answer(decision);
        }
        if (request.Kind == RequestKind.Questions && request.Questions.Count > 0)
        {
            question = new QuestionCardView(request, waiting, look, strings, AnswerOnce, compact);
            Children.Add(question);
        }
        else
        {
            permission = new PermissionCardView(request, waiting, look, strings, AnswerOnce, compact);
            Children.Add(permission);
        }
    }

    public PermissionRequest Request { get; }

    public void SetWaiting(int waiting)
    {
        permission?.SetWaiting(waiting);
        question?.SetWaiting(waiting);
    }

    /// <summary>The card is on screen again (the panel opened): its buttons wait the safety delay again.</summary>
    public void Rearm()
    {
        permission?.Rearm();
        question?.Rearm();
    }
}

/// <summary>
/// The card's first line: the agent's mark, "Claude • title · project", which question of how
/// many, and how many more requests wait.
/// </summary>
internal sealed class RequestHeader : Grid
{
    private readonly Localizer strings;
    private readonly TextBlock step;
    private readonly Border more = new() { CornerRadius = new CornerRadius(7), Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock moreText;

    public RequestHeader(PermissionRequest request, PanelLook look, Localizer strings)
    {
        this.strings = strings;
        ColumnSpacing = 5;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Children.Add(new AgentGlyph(request.Agent, look.Size(12)));
        var asker = AgentUi.Text(look, PanelLook.Caption, look.Secondary);
        asker.Text = AgentUi.Asker(request);
        SetColumn(asker, 1);
        Children.Add(asker);
        step = AgentUi.Text(look, PanelLook.Caption, look.Secondary, FontWeights.SemiBold);
        step.Visibility = Visibility.Collapsed;
        SetColumn(step, 2);
        Children.Add(step);
        moreText = AgentUi.Text(look, PanelLook.Caption, look.Foreground, FontWeights.Bold);
        more.Child = moreText;
        more.Background = AgentUi.Brush(ThemeLook.SystemOrange, 0.3);
        SetColumn(more, 3);
        Children.Add(more);
    }

    public void SetWaiting(int waiting)
    {
        more.Visibility = waiting > 0 ? Visibility.Visible : Visibility.Collapsed;
        moreText.Text = strings.Format("+%lld", waiting);
        AutomationProperties.SetName(more, strings.Plural("%lld more requests waiting", waiting));
    }

    /// <summary>"2 of 3" for a request with several questions; nothing with one.</summary>
    public void SetStep(int index, int count)
    {
        step.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        step.Text = strings.Format("%lld of %lld", index + 1, count);
    }
}
