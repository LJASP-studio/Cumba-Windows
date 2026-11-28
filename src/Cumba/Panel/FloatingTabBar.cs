using System.Numerics;
using Cumba.Core.Notch;
using Cumba.Notch;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Cumba.NotchPanel;

/// <summary>
/// The tabs as a bar of their own under the open panel, in a capsule of the panel's
/// material: the open tab with its name (Compact), symbols with a dot under the open one
/// (Symbols), or dots.
/// </summary>
internal sealed class FloatingTabBar : Grid
{
    private readonly TabState tabs;
    private readonly Grid backHost = new() { IsHitTestVisible = false };
    private readonly StackPanel items = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly Compositor compositor;
    private readonly ContainerVisual layer;
    private readonly ShapeVisual shadow;
    private readonly List<(CompositionRoundedRectangleGeometry Geometry, float Expand)> shadowBands = [];
    private readonly ShapeVisual capsule;
    private readonly CompositionRoundedRectangleGeometry fillGeometry;
    private readonly CompositionRoundedRectangleGeometry strokeGeometry;
    private readonly CompositionColorBrush fill;
    private PanelLook? look;
    private TabBarStyle style;

    public FloatingTabBar(TabState tabs)
    {
        this.tabs = tabs;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        Children.Add(backHost);
        Children.Add(items);

        compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        layer = compositor.CreateContainerVisual();
        // The Mac's bar shadow: black at 35 %, radius 8, 3 down.
        shadow = compositor.CreateShapeVisual();
        foreach (var (expand, opacity) in Notch.SoftShadow.Bands(sigma: 4, opacity: 0.35, step: 1.5))
        {
            var band = compositor.CreateRoundedRectangleGeometry();
            var shape = compositor.CreateSpriteShape(band);
            shape.FillBrush = Notch.SoftShadow.Brush(compositor, opacity);
            shadow.Shapes.Add(shape);
            shadowBands.Add((band, expand));
        }
        layer.Children.InsertAtTop(shadow);
        capsule = compositor.CreateShapeVisual();
        fill = compositor.CreateColorBrush();
        fillGeometry = compositor.CreateRoundedRectangleGeometry();
        var fillShape = compositor.CreateSpriteShape(fillGeometry);
        fillShape.FillBrush = fill;
        strokeGeometry = compositor.CreateRoundedRectangleGeometry();
        var strokeShape = compositor.CreateSpriteShape(strokeGeometry);
        strokeShape.StrokeBrush = compositor.CreateColorBrush(Color.FromArgb(26, 255, 255, 255));
        strokeShape.StrokeThickness = 1;
        capsule.Shapes.Add(fillShape);
        capsule.Shapes.Add(strokeShape);
        layer.Children.InsertAtTop(capsule);
        ElementCompositionPreview.SetElementChildVisual(backHost, layer);
        SizeChanged += (_, e) => Resize((float)e.NewSize.Width, (float)e.NewSize.Height);
        tabs.Changed += _ => Build();
    }

    public void Refresh(PanelLook newLook, TabBarStyle newStyle)
    {
        look = newLook;
        style = newStyle;
        fill.Color = newLook.BarFill;
        Height = style == TabBarStyle.Dots ? 22 : 34;
        items.Padding = new Thickness(style == TabBarStyle.Dots ? 8 : 4, 0, style == TabBarStyle.Dots ? 8 : 4, 0);
        Build();
    }

    private void Resize(float width, float height)
    {
        var size = new Vector2(width, height);
        layer.Size = size;
        capsule.Size = size;
        shadow.Size = size + new Vector2(40);
        shadow.Offset = new Vector3(-20, -20, 0);
        foreach (var (band, expand) in shadowBands)
        {
            band.Offset = new Vector2(20 - expand, 20 + 3 - expand);
            band.Size = size + new Vector2(2 * expand);
            band.CornerRadius = new Vector2(Math.Max(0, height / 2 + expand));
        }
        fillGeometry.Size = size;
        fillGeometry.CornerRadius = new Vector2(height / 2);
        strokeGeometry.Offset = new Vector2(0.5f);
        strokeGeometry.Size = size - new Vector2(1);
        strokeGeometry.CornerRadius = new Vector2(Math.Max(0, height / 2 - 0.5f));
    }

    private void Build()
    {
        if (look is null)
        {
            return;
        }
        items.Children.Clear();
        for (var i = 0; i < tabs.Tabs.Count; i++)
        {
            var tab = tabs.Tabs[i];
            var selected = i == tabs.Index;
            var item = style switch
            {
                TabBarStyle.Compact => Compact(tab.Symbol, tab.Title, selected),
                TabBarStyle.Icons => Symbol(tab.Symbol, selected),
                _ => Dot(selected),
            };
            item.Background ??= PanelLook.Clear;
            item.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(item, tab.Title);
            ToolTipService.SetToolTip(item, tab.Title);
            var index = i;
            item.Tapped += (_, e) =>
            {
                e.Handled = true;
                tabs.SelectIndex(index, animated: true);
            };
            items.Children.Add(item);
        }
    }

    private FontIcon Icon(string symbol, bool selected) => new()
    {
        FontFamily = new FontFamily(SymbolMap.FontFamily),
        Glyph = SymbolMap.Glyph(symbol, selected),
        FontSize = 13,
        Foreground = selected ? look!.Foreground : look!.Secondary,
    };

    private Grid Compact(string symbol, string title, bool selected)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Icon(symbol, selected));
        if (selected)
        {
            row.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                FontFamily = look!.Font ?? FontFamily.XamlAutoFontFamily,
                Foreground = look.Foreground,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var item = new Grid
        {
            Height = 26,
            Padding = new Thickness(selected ? 11 : 8, 0, selected ? 11 : 8, 0),
            CornerRadius = new CornerRadius(13),
            Background = selected ? PanelLook.White(0.16) : null,
        };
        item.Children.Add(row);
        return item;
    }

    private Grid Symbol(string symbol, bool selected)
    {
        var column = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Icon(symbol, selected));
        column.Children.Add(new Ellipse
        {
            Width = 4,
            Height = 4,
            Fill = selected ? look!.Foreground : PanelLook.Clear,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var item = new Grid { Width = 32, Height = 30 };
        item.Children.Add(column);
        return item;
    }

    private Grid Dot(bool selected)
    {
        var item = new Grid { Padding = new Thickness(2, 8, 2, 8) };
        item.Children.Add(new Border
        {
            Width = selected ? 18 : 6,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = selected ? look!.Foreground : new SolidColorBrush(look!.Theme.Secondary.ToColor(0.6)),
        });
        return item;
    }
}
