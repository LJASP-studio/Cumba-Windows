using Cumba.Core.Timers;
using Cumba.Live;
using Cumba.NotchPanel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// A countdown beside the notch (a timer, a Pomodoro round, Keep Awake for a while): its
/// symbol on one side, the time left on the other. The seconds step once a second at most,
/// and only while it's shown.
/// </summary>
internal sealed class CountdownPeek : PeekContent
{
    private readonly FontIcon icon = PeekParts.Icon();
    private readonly TextBlock time = SmallWidgetParts.Tabular(PeekParts.Text());
    private readonly CountdownTicker ticker;
    private PeekStyle? style;
    private Brush? tint;
    private DateTimeOffset? endsAt;
    private bool shown;

    public CountdownPeek()
    {
        ticker = new CountdownTicker(DispatcherQueue.GetForCurrentThread(), ShowTime);
        Leading = new Grid { Children = { icon } };
        Trailing = new Grid { Children = { PeekParts.Fit(time) } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    /// <param name="label">What counts down, for Narrator: "Timer", "Focus", "Keep Awake".</param>
    /// <param name="color">The symbol's color; null for the theme's text color.</param>
    public void Set(string glyph, string label, DateTimeOffset newEndsAt, Brush? color = null)
    {
        icon.Glyph = glyph;
        AutomationProperties.SetName(icon, label);
        tint = color;
        endsAt = newEndsAt;
        Paint();
        ShowTime();
        ticker.Set(endsAt, shown);
    }

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        PeekParts.Size(icon, time, newStyle);
        Paint();
    }

    public override void SetShown(bool isShown)
    {
        shown = isShown;
        ShowTime();
        ticker.Set(endsAt, shown);
    }

    private void Paint()
    {
        if ((tint ?? style?.Foreground) is { } brush)
        {
            icon.Foreground = brush;
        }
    }

    private void ShowTime()
    {
        if (endsAt is { } end)
        {
            time.Text = CountdownText.Format(end - DateTimeOffset.UtcNow);
        }
    }
}

/// <summary>
/// A symbol in a color on one side and a short text on the other: a timer that's done, a
/// Pomodoro round that ended, Keep Awake on, the charger plugged in.
/// </summary>
internal sealed class SymbolTextPeek : PeekContent
{
    private readonly FontIcon icon = PeekParts.Icon();
    private readonly TextBlock text = SmallWidgetParts.Tabular(PeekParts.Text());
    private PeekStyle? style;
    private Brush? tint;

    public SymbolTextPeek()
    {
        Leading = new Grid { Children = { icon } };
        Trailing = new Grid { Children = { PeekParts.Fit(text) } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    /// <param name="color">The symbol's color; null for the theme's text color.</param>
    /// <param name="bold">The Mac's bold for "Done" and a round's end.</param>
    /// <param name="label">What the symbol stands for, for Narrator.</param>
    public void Set(string glyph, Brush? color, string value, bool bold, string label)
    {
        icon.Glyph = glyph;
        AutomationProperties.SetName(icon, label);
        tint = color;
        text.Text = value;
        text.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal;
        Paint();
    }

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        PeekParts.Size(icon, text, newStyle);
        Paint();
    }

    private void Paint()
    {
        if ((tint ?? style?.Foreground) is { } brush)
        {
            icon.Foreground = brush;
        }
    }
}

/// <summary>The sizes and fonts the peeks share, as the indicators beside the notch use them.</summary>
internal static class PeekParts
{
    public static FontIcon Icon() => new()
    {
        FontFamily = new FontFamily(SymbolMap.FontFamily),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static TextBlock Text() => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.NoWrap,
        MaxLines = 1,
    };

    /// <summary>Centered in its side, and smaller rather than cut off when it doesn't fit (the Mac's minimumScaleFactor).</summary>
    public static Viewbox Fit(TextBlock text) => new()
    {
        Child = text,
        StretchDirection = StretchDirection.DownOnly,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static void Size(FontIcon icon, TextBlock text, PeekStyle style)
    {
        icon.FontSize = Math.Max(14, style.Height * 0.46);
        text.FontSize = Math.Max(12, style.Height * 0.4);
        text.FontFamily = style.RoundedFont ?? FontFamily.XamlAutoFontFamily;
        text.Foreground = style.Foreground;
    }
}
