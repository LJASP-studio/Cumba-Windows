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
    /// <summary>hand.raised: Windows asks for permission with a shield.</summary>
    public const string Permission = "";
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

    public static FontIcon Icon(string glyph, double size, Brush brush) =>
        new() { FontFamily = Icons, Glyph = glyph, FontSize = size, Foreground = brush };

    /// <summary>An icon beside a text, aligned on the text's first line.</summary>
    public static Grid Labeled(FontIcon icon, FrameworkElement text, double spacing = 5)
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

    /// <summary>Dark or white ink for a label on a filled button of this color, whichever reads better.</summary>
    public static SolidColorBrush InkOn(HexColor fill)
    {
        var luminance = (0.2126 * fill.Red + 0.7152 * fill.Green + 0.0722 * fill.Blue) / 255;
        return luminance > 0.5 ? Brush(new HexColor(0, 0, 0), 0.85) : Brush(new HexColor(255, 255, 255));
    }
}
