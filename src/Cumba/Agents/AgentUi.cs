using Cumba.Core.Agents;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Agents;

/// <summary>Segoe Fluent Icons glyphs for the agent views, by the Mac's SF Symbol they stand for.</summary>
internal static class AgentGlyphs
{
    /// <summary>apple.terminal.fill: Codex's mark, and the widget's symbol.</summary>
    public const string Terminal = "";
    /// <summary>list.bullet (the Progress page), also a plan's mark.</summary>
    public const string Progress = "";
    /// <summary>gauge (the Usage page).</summary>
    public const string Usage = "";
    /// <summary>rectangle.stack (the list of sessions).</summary>
    public const string Sessions = "";
    public const string Back = "";
    public const string Working = "";
    /// <summary>
    /// hand.raised: Segoe Fluent Icons has no raised hand, so it's the one of Segoe UI Emoji,
    /// drawn in a single color like the other glyphs (see <see cref="AgentUi.FontFor"/>).
    /// </summary>
    public const string Permission = "\u270B";
    public const string Waiting = "";
    public const string Done = "";
    public const string Failed = "";
    public const string Stopped = "";
    public const string Folder = "";
    public const string Question = "";
    public const string Checked = "";
    public const string Unchecked = "";
    public const string RadioOn = "";
    public const string RadioOff = "";
    public const string Down = "";
    public const string CheckMark = "";
    public const string More = "";
    /// <summary>Brings the agent's terminal window forward.</summary>
    public const string Open = "";
}

/// <summary>Colors and text helpers the agent views share.</summary>
internal static class AgentUi
{
    /// <summary>The Mac's dark-mode yellow, for a session waiting for you.</summary>
    public static readonly HexColor Yellow = new(0xFF, 0xD6, 0x0A);

    public static readonly FontFamily Icons = new(SymbolMap.FontFamily);
    private static readonly FontFamily Emoji = new("Segoe UI Emoji");

    /// <summary>The font a glyph of <see cref="AgentGlyphs"/> is drawn in (with color fonts off for the hand).</summary>
    public static FontFamily FontFor(string glyph) => glyph == AgentGlyphs.Permission ? Emoji : Icons;
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    public static SolidColorBrush Brush(HexColor color, double opacity = 1) => new(color.ToColor(opacity));

    public static SolidColorBrush Brush(AgentKind agent) => Brush(agent.Color());

    /// <summary>A line of panel text; more lines wrap and end in an ellipsis.</summary>
    public static TextBlock Text(PanelLook look, double points, Brush? brush = null, Windows.UI.Text.FontWeight? weight = null, int lines = 1)
    {
        return new TextBlock
        {
            FontSize = look.Size(points),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = brush ?? look.Foreground,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = lines == 1 ? TextWrapping.NoWrap : TextWrapping.Wrap,
            MaxLines = lines,
        };
    }

    /// <summary>A glyph of <see cref="AgentGlyphs"/>; the raised hand is text, so it can be drawn in one color.</summary>
    public static FrameworkElement Icon(string glyph, double size, Brush brush) => glyph == AgentGlyphs.Permission
        ? new TextBlock
        {
            Text = glyph,
            FontFamily = Emoji,
            IsColorFontEnabled = false,
            FontSize = size,
            Foreground = brush,
            LineHeight = size,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextLineBounds = TextLineBounds.Tight,
            VerticalAlignment = VerticalAlignment.Center,
        }
        : new FontIcon { FontFamily = Icons, Glyph = glyph, FontSize = size, Foreground = brush };

    /// <summary>An icon beside a text, aligned on the text's first line.</summary>
    public static Grid Labeled(FrameworkElement icon, FrameworkElement text, double spacing = 5)
    {
        var row = new Grid { ColumnSpacing = spacing };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 0, 0);
        row.Children.Add(icon);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    /// <summary>"Claude • Notch texts · app › docs", without the project twice.</summary>
    public static string Asker(PermissionRequest request)
    {
        var parts = new List<string> { request.Agent.Name() };
        if (request.SessionTitle.Length > 0 && !request.Project.StartsWith(request.SessionTitle, StringComparison.Ordinal))
        {
            parts.Add(request.SessionTitle);
        }
        var text = string.Join(" • ", parts);
        return request.Project.Length == 0 ? text : text + " · " + request.Project;
    }

    /// <summary>The label of a filled button of this color: white, or black where white falls below 3:1.</summary>
    public static SolidColorBrush InkOn(HexColor fill) =>
        Brush(fill.NeedsDarkInk ? new HexColor(0, 0, 0) : new HexColor(255, 255, 255));
}
