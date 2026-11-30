using Cumba.Core.Agents;
using Cumba.Live;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Agents;

/// <summary>Sizes the agent peeks share, from the closed notch's height.</summary>
internal static class AgentPeekSizes
{
    /// <summary>The agent's mark: 18 points beside the Mac's notch, about half its height.</summary>
    public static double Glyph(PeekStyle style) => Math.Round(Math.Max(12, style.Height * 0.48));

    public static double Badge(PeekStyle style) => Math.Round(Math.Max(15, style.Height * 0.5));
}

/// <summary>An agent at work: its mark on one side, a turning ring on the other.</summary>
internal sealed class AgentWorkingPeek : PeekContent
{
    private readonly AgentGlyph glyph = new(AgentKind.Claude, 18);
    private readonly AgentSpinner spinner;
    private AgentKind agent;
    private PeekStyle? style;
    private bool shown;

    /// <param name="label">"Working", for Narrator.</param>
    public AgentWorkingPeek(string label)
    {
        spinner = new AgentSpinner(label);
        Leading = new Grid { Children = { glyph } };
        Trailing = new Grid { Children = { spinner } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    public void Set(AgentKind newAgent)
    {
        if (newAgent == agent && style is not null)
        {
            return;
        }
        agent = newAgent;
        if (style is not null)
        {
            Apply(style);
        }
    }

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        glyph.Set(agent, AgentPeekSizes.Glyph(newStyle));
        spinner.Apply(Math.Max(14, newStyle.Height * 0.45), agent, newStyle.ReducesMotion);
        spinner.SetRunning(shown);
    }

    public override void SetShown(bool isShown)
    {
        shown = isShown;
        spinner.SetRunning(shown);
    }
}

/// <summary>A notice from an agent once it's beside the notch: its mark on one side, the notice's badge on the other.</summary>
internal sealed class AgentNoticePeek : PeekContent
{
    private readonly AgentGlyph glyph = new(AgentKind.Claude, 18);
    private readonly NoticeBadge badge = new();
    private AgentKind agent;
    private AgentNotice notice = AgentNotice.Done;
    private string label = "";
    private PeekStyle? style;

    public AgentNoticePeek()
    {
        Leading = new Grid { Children = { glyph } };
        Trailing = new Grid { Children = { badge } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    /// <param name="title">The notice's title ("Claude is done"), for Narrator.</param>
    public void Set(AgentKind newAgent, AgentNotice newNotice, string title)
    {
        agent = newAgent;
        notice = newNotice;
        label = title;
        if (style is not null)
        {
            Apply(style);
        }
    }

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        glyph.Set(agent, AgentPeekSizes.Glyph(newStyle));
        badge.Set(notice, AgentPeekSizes.Badge(newStyle), label);
    }
}

/// <summary>Requests waiting for the user: the asking agent's mark, and a permission badge with how many more wait.</summary>
internal sealed class AgentPermissionPeek : PeekContent
{
    private readonly AgentGlyph glyph = new(AgentKind.Claude, 18);
    private readonly NoticeBadge badge = new();
    private readonly TextBlock more = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private AgentKind agent;
    private int count = 1;
    private string label = "";
    private PeekStyle? style;

    public AgentPermissionPeek()
    {
        Leading = new Grid { Children = { glyph } };
        Trailing = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { badge, more },
        };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    /// <param name="title">"Claude needs your permission", for Narrator.</param>
    public void Set(AgentKind newAgent, int requests, string title)
    {
        agent = newAgent;
        count = requests;
        label = title;
        if (style is not null)
        {
            Apply(style);
        }
    }

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        glyph.Set(agent, AgentPeekSizes.Glyph(newStyle));
        badge.Set(AgentNotice.Permission, AgentPeekSizes.Badge(newStyle), label);
        more.Text = count > 1 ? $"+{count - 1}" : "";
        more.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        more.FontSize = Math.Max(10, newStyle.Height * 0.32);
        more.Foreground = newStyle.Foreground;
        more.FontFamily = newStyle.RoundedFont ?? FontFamily.XamlAutoFontFamily;
    }
}
