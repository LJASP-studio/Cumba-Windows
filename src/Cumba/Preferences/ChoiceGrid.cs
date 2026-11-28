using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Cumba.Preferences;

/// <summary>
/// Cards side by side, as many as fit at a minimum width, stretched to fill the row: the
/// Mac's adaptive grid.
/// </summary>
internal sealed class ChoiceGrid : Panel
{
    public double MinItemWidth { get; init; } = 112;
    public double ColumnSpacing { get; init; } = 12;
    public double RowSpacing { get; init; } = 14;

    private int Columns(double width) =>
        double.IsInfinity(width) ? Math.Max(1, Children.Count)
            : Math.Max(1, (int)((width + ColumnSpacing) / (MinItemWidth + ColumnSpacing)));

    private double ItemWidth(double width, int columns) =>
        double.IsInfinity(width) ? MinItemWidth : (width - ColumnSpacing * (columns - 1)) / columns;

    protected override Size MeasureOverride(Size available)
    {
        var columns = Columns(available.Width);
        var itemWidth = ItemWidth(available.Width, columns);
        double height = 0, row = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(itemWidth, double.PositiveInfinity));
            row = Math.Max(row, Children[i].DesiredSize.Height);
            if (i % columns == columns - 1 || i == Children.Count - 1)
            {
                height += row + (height > 0 ? RowSpacing : 0);
                row = 0;
            }
        }
        var width = double.IsInfinity(available.Width) ? columns * itemWidth + (columns - 1) * ColumnSpacing : available.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var columns = Columns(final.Width);
        var itemWidth = ItemWidth(final.Width, columns);
        double y = 0;
        for (var start = 0; start < Children.Count; start += columns)
        {
            var count = Math.Min(columns, Children.Count - start);
            double row = 0;
            for (var i = 0; i < count; i++)
            {
                row = Math.Max(row, Children[start + i].DesiredSize.Height);
            }
            for (var i = 0; i < count; i++)
            {
                Children[start + i].Arrange(new Rect((itemWidth + ColumnSpacing) * i, y, itemWidth, row));
            }
            y += row + RowSpacing;
        }
        return final;
    }
}

/// <summary>A picture that is drawn again for its width, like a SwiftUI GeometryReader.</summary>
internal sealed class PreviewHost : Grid
{
    private readonly Func<double, UIElement> draw;
    private double drawnWidth = -1;

    public PreviewHost(Func<double, UIElement> draw)
    {
        this.draw = draw;
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - drawnWidth) > 0.5)
            {
                Draw(e.NewSize.Width);
            }
        };
    }

    public void Redraw()
    {
        if (drawnWidth > 0)
        {
            Draw(drawnWidth);
        }
    }

    private void Draw(double width)
    {
        drawnWidth = width;
        Children.Clear();
        Children.Add(draw(width));
    }
}

/// <summary>
/// A card to pick: a picture above its name, outlined in the accent color when chosen (the
/// Mac's ChoiceCard). A button, so it takes focus and Enter or Space picks it.
/// </summary>
internal sealed class ChoiceCard : Button
{
    private static readonly string[] PlainBrushes =
    [
        "ButtonBackground", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed",
        "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed",
    ];

    private readonly Border outline;
    private readonly TextBlock label;

    public ChoiceCard(string id, string title, bool selected, PreviewHost picture)
    {
        foreach (var key in PlainBrushes)
        {
            Resources[key] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        Picture = picture;
        // The outline lies over the picture, as the Mac's overlay does, so choosing a card
        // doesn't move its picture.
        outline = new Border { Style = SettingsUi.Style("CumbaChoice"), IsHitTestVisible = false };
        var frame = new Grid { Height = Previews.Height };
        frame.Children.Add(picture);
        frame.Children.Add(outline);
        label = new TextBlock
        {
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(frame);
        stack.Children.Add(label);
        Content = stack;
        Padding = new Thickness(0);
        BorderThickness = new Thickness(0);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetAutomationId(this, id);
        Title = title;
        IsSelected = selected;
    }

    public PreviewHost Picture { get; }

    public string Title
    {
        get => label.Text;
        set
        {
            label.Text = value;
            AutomationProperties.SetName(this, value);
        }
    }

    public bool IsSelected
    {
        get => outline.BorderThickness.Left > 1;
        set
        {
            outline.BorderThickness = new Thickness(value ? 2.5 : 1);
            outline.BorderBrush = value
                ? (Brush)SettingsUi.Styles["CumbaSelectedStroke"]
                : (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
            label.FontWeight = value ? FontWeights.SemiBold : FontWeights.Normal;
            label.Foreground = (Brush)Application.Current.Resources[value ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush"];
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChoicePeer(this);

    /// <summary>Tells screen readers the card is selected, as the Mac's isSelected trait does.</summary>
    private sealed class ChoicePeer(ChoiceCard owner) : ButtonAutomationPeer(owner), Microsoft.UI.Xaml.Automation.Provider.ISelectionItemProvider
    {
        protected override object GetPatternCore(PatternInterface pattern) =>
            pattern == PatternInterface.SelectionItem ? this : base.GetPatternCore(pattern);

        public bool IsSelected => owner.IsSelected;

        public Microsoft.UI.Xaml.Automation.Provider.IRawElementProviderSimple? SelectionContainer => null;

        public void AddToSelection() => owner.Pick();

        public void RemoveFromSelection()
        {
        }

        public void Select() => owner.Pick();
    }

    private void Pick() =>
        (FrameworkElementAutomationPeer.FromElement(this) as ButtonAutomationPeer)?.Invoke();
}
