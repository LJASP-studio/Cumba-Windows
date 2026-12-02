using Cumba.Core.Agents;
using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace Cumba.Agents;

/// <summary>
/// The agent's last answer or question under a small label. Its start is cut at the end of a
/// sentence; a click opens all of it (scrolling when the tab is too short) and a second click
/// closes it again. Inline Markdown is drawn, and links lead nowhere.
/// </summary>
internal sealed partial class AgentBubble : Pressable
{
    private readonly AgentSession session;
    private readonly AgentPanelState state;
    private readonly Action toggled;
    private readonly bool isExpanded;
    private readonly bool previewIsCut;
    private readonly TextBlock? preview;
    private readonly TextBlock more;
    private readonly Border frame = new()
    {
        CornerRadius = new CornerRadius(12),
        BorderThickness = new Thickness(1),
        BorderBrush = PanelLook.White(0.1),
        Background = PanelLook.White(0.08),
        Padding = new Thickness(10, 6, 10, 6),
    };

    /// <param name="toggled">The answer opened or closed; the panel draws again.</param>
    public AgentBubble(AgentSession session, AgentPanelState state, PanelLook look, Localizer strings, bool detailed, Action toggled)
    {
        this.session = session;
        this.state = state;
        this.toggled = toggled;
        var detail = session.Detail ?? "";
        isExpanded = state.IsExpanded(session);
        var cut = AgentText.PreviewOf(detail, AgentPanelState.PreviewLimit(detailed));
        previewIsCut = cut.IsCut;

        var stack = new Grid { RowSpacing = 3 };
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = AgentUi.Text(look, PanelLook.Caption, look.Secondary, FontWeights.SemiBold);
        label.Text = strings[session.DetailKind == DetailKind.Question ? "Question" : "Last reply"].ToUpper(strings.Culture);
        stack.Children.Add(label);

        FrameworkElement text;
        if (isExpanded)
        {
            var full = Body(look, lines: 0);
            Fill(full, AgentText.Full(detail));
            // The whole answer when the tab has room for it, else in a box that scrolls.
            text = new ScrollViewer
            {
                Content = full,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
        }
        else
        {
            preview = Body(look, lines: AgentPanelState.LineLimit(detailed));
            Fill(preview, cut.Text);
            // Cut at a sentence, or by the line limit when the lines run short.
            preview.IsTextTrimmedChanged += (_, _) => ShowMore();
            text = preview;
        }
        Grid.SetRow(text, 1);
        stack.Children.Add(text);

        more = AgentUi.Text(look, PanelLook.Caption, AgentUi.Brush(session.Agent), FontWeights.Medium);
        more.Text = strings["More…"];
        Grid.SetRow(more, 2);
        stack.Children.Add(more);

        frame.Child = stack;
        Children.Add(frame);
        VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(this, label.Text);
        Click += () =>
        {
            if (!CanOpen)
            {
                return;
            }
            state.ToggleExpanded(this.session);
            this.toggled();
        };
        ShowMore();
    }

    private bool IsCut => previewIsCut || preview?.IsTextTrimmed == true;

    private bool CanOpen => IsCut || isExpanded;

    protected override void ShowState()
    {
        frame.Background = PanelLook.White(IsPressed ? 0.14 : IsHovered && CanOpen ? 0.11 : 0.08);
    }

    private void ShowMore()
    {
        more.Visibility = IsCut && !isExpanded ? Visibility.Visible : Visibility.Collapsed;
        UseHandCursor(CanOpen);
    }

    private static TextBlock Body(PanelLook look, int lines) => new()
    {
        FontSize = look.Size(PanelLook.Callout),
        FontFamily = look.Font ?? Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily,
        Foreground = look.Foreground,
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = lines > 0 ? TextTrimming.WordEllipsis : TextTrimming.None,
        MaxLines = lines,
    };

    /// <summary>Inline Markdown as styled runs: bold, italics, code in a monospaced font, struck text.</summary>
    public static void Fill(TextBlock block, string markdown)
    {
        block.Inlines.Clear();
        foreach (var run in InlineMarkdown.Parse(markdown))
        {
            var lines = run.Text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    block.Inlines.Add(new LineBreak());
                }
                if (lines[i].Length == 0)
                {
                    continue;
                }
                var piece = new Run { Text = lines[i] };
                if (run.Style.HasFlag(InlineStyle.Bold))
                {
                    piece.FontWeight = FontWeights.SemiBold;
                }
                if (run.Style.HasFlag(InlineStyle.Italic))
                {
                    piece.FontStyle = Windows.UI.Text.FontStyle.Italic;
                }
                if (run.Style.HasFlag(InlineStyle.Code))
                {
                    piece.FontFamily = AgentUi.Mono;
                }
                if (run.Style.HasFlag(InlineStyle.Strike))
                {
                    piece.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
                }
                block.Inlines.Add(piece);
            }
        }
    }
}
