using Cumba.Core.Scripts;
using Cumba.Live;
using Cumba.Widgets;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Cumba.Scripts;

/// <summary>
/// A script's activity beside the notch, as on the Mac: its symbol on one side; on the other
/// the title, or a short bar when the script sends progress (the title is then only read out).
/// A long title gets smaller, down to 70%, then is cut with an ellipsis.
/// </summary>
internal sealed class ScriptPeek : PeekContent
{
    private const double MinimumScale = 0.7;
    private const double BarWidth = 44;
    /// <summary>Room kept from the notch's rounded outer corner, and a little from its middle.</summary>
    private static readonly Thickness TitleMargin = new(2, 0, 10, 0);

    private readonly FontIcon icon = PeekParts.Icon();
    private readonly TextBlock title = PeekParts.Text();
    private readonly Grid bar = new() { Width = BarWidth, Height = 7, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border fill = new() { CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid trailing = new();
    private double fontSize = 12;
    private double progress;

    public ScriptPeek(string id)
    {
        Id = id;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = TitleMargin;
        bar.Children.Add(new Border { Background = PanelLook.White(0.18), CornerRadius = new CornerRadius(3.5) });
        bar.Children.Add(fill);
        trailing.Children.Add(title);
        trailing.Children.Add(bar);
        trailing.SizeChanged += (_, _) => FitTitle();
        Leading = new Grid { Children = { icon } };
        Trailing = trailing;
    }

    /// <summary>The activity's id as the live activities know it.</summary>
    public string Id { get; }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    public void Set(ScriptActivity activity)
    {
        icon.Glyph = ScriptSymbols.Glyph(activity.Symbol);
        ToolTipService.SetToolTip(icon, activity.Title);
        AutomationProperties.SetName(icon, activity.Title);
        title.Text = activity.Title;
        var hasProgress = activity.Progress is not null;
        progress = activity.Progress ?? 0;
        title.Visibility = hasProgress ? Visibility.Collapsed : Visibility.Visible;
        bar.Visibility = hasProgress ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(bar, $"{activity.Title} {Math.Round(progress * 100)}%");
        fill.Width = BarWidth * progress;
        FitTitle();
    }

    public override void Apply(PeekStyle style)
    {
        PeekParts.Size(icon, title, style);
        fontSize = title.FontSize;
        icon.Foreground = style.Foreground;
        fill.Background = style.Indicator;
        FitTitle();
    }

    private void FitTitle()
    {
        title.FontSize = fontSize;
        var room = trailing.ActualWidth - TitleMargin.Left - TitleMargin.Right;
        if (room <= 0 || title.Visibility != Visibility.Visible)
        {
            return;
        }
        title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = title.DesiredSize.Width;
        if (width > room)
        {
            title.FontSize = fontSize * Math.Max(MinimumScale, room / width);
        }
    }
}
