using System.Numerics;
using Cumba.Core.Notch;
using Cumba.Shell;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// Inside of the open panel, laid out once at its full size: the palms behind, then a top
/// band with the pin button (and the tabs in the "At the Top" style), the open tab's page,
/// and the tabs at the bottom in the "In the Panel" style. Pages slide sideways.
/// </summary>
internal sealed class PanelView : Grid
{
    private const double SidePadding = 28;

    private readonly AppModel model;
    private readonly TabState tabs;
    private readonly Grid band = new();
    private readonly Grid pager = new();
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal };
    private readonly InPanelTabBar topBar;
    private readonly InPanelTabBar bottomBar;
    private readonly PanelButton pin;
    private readonly FontIcon pinIcon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };
    private readonly Visual stripVisual;
    private double pageWidth = 1;

    public PanelView(AppModel model, TabState tabs)
    {
        this.model = model;
        this.tabs = tabs;
        IsTabStop = false;
        SceneryLayer = new Grid { IsHitTestVisible = false };
        ContentLayer = new Grid();
        Children.Add(SceneryLayer);
        Children.Add(ContentLayer);

        ContentLayer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        ContentLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        ContentLayer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar = new InPanelTabBar(tabs) { HorizontalAlignment = HorizontalAlignment.Left };
        band.Children.Add(topBar);
        pin = new PanelButton(pinIcon) { VerticalAlignment = VerticalAlignment.Center };
        pin.Click += () => PinToggled?.Invoke();
        SetColumn(pin, 1);
        band.Children.Add(pin);
        ContentLayer.Children.Add(band);

        pager.Margin = new Thickness(0, 8, 0, 0);
        pager.Children.Add(strip);
        pager.SizeChanged += (_, e) => pager.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        SetRow(pager, 1);
        ContentLayer.Children.Add(pager);

        bottomBar = new InPanelTabBar(tabs) { HorizontalAlignment = HorizontalAlignment.Center, Height = NotchGeometry.BottomTabBarHeight };
        SetRow(bottomBar, 2);
        ContentLayer.Children.Add(bottomBar);

        ElementCompositionPreview.SetIsTranslationEnabled(strip, true);
        stripVisual = ElementCompositionPreview.GetElementVisual(strip);
        tabs.Changed += animated => ShowPage(animated);
    }

    /// <summary>Behind the content; fades in on its own when the panel opens.</summary>
    public Grid SceneryLayer { get; }

    /// <summary>Everything else; materializes once the shape is mostly open.</summary>
    public Grid ContentLayer { get; }

    public event Action? PinToggled;

    public void SetPinned(bool pinned)
    {
        pin.IsSelected = pinned;
        pinIcon.Glyph = SymbolMap.Glyph("pin", pinned);
        pin.Label = model.Strings[pinned ? "Unpin panel" : "Pin panel"];
    }

    /// <summary>Lays the panel out again for the theme, the panel size and the tabs.</summary>
    public void Refresh(PanelLook newLook, NotchGeometry geometry)
    {
        Width = geometry.OpenSize.Width;
        Height = geometry.OpenSize.Height;
        var style = geometry.TabBarStyle;
        var inPanel = geometry.ShowsTabBar && style == TabBarStyle.InPanel;
        ContentLayer.Padding = new Thickness(SidePadding, 0, SidePadding, inPanel ? 4 : 14);
        band.Height = geometry.ClosedSize.Height;
        pinIcon.FontSize = newLook.Size(PanelLook.Body);
        pinIcon.Foreground = newLook.Foreground;
        topBar.Visibility = geometry.ShowsTabBar && style == TabBarStyle.Top ? Visibility.Visible : Visibility.Collapsed;
        bottomBar.Visibility = inPanel ? Visibility.Visible : Visibility.Collapsed;
        topBar.Refresh(newLook, model);
        bottomBar.Refresh(newLook, model);
        SetPinned(pin.IsSelected);

        pageWidth = Math.Max(1, geometry.OpenSize.Width - 2 * SidePadding);
        strip.Children.Clear();
        foreach (var _ in tabs.Tabs)
        {
            strip.Children.Add(EmptyPage(newLook));
        }
        PanelScenery.Fill(SceneryLayer, model, geometry);
        ShowPage(false);
    }

    private Grid EmptyPage(PanelLook panelLook)
    {
        var page = new Grid { Width = pageWidth };
        page.Children.Add(new TextBlock
        {
            Text = model.Strings["This tab is empty."],
            FontSize = panelLook.Size(PanelLook.Callout),
            FontFamily = panelLook.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = panelLook.Secondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        return page;
    }

    private void ShowPage(bool animated)
    {
        var x = (float)(-tabs.Index * pageWidth);
        stripVisual.StopAnimation("Translation.X");
        if (!animated)
        {
            stripVisual.Properties.InsertVector3("Translation", new Vector3(x, 0, 0));
            return;
        }
        var spring = stripVisual.Compositor.CreateSpringScalarAnimation();
        spring.FinalValue = x;
        spring.Period = TimeSpan.FromSeconds(0.35);
        spring.DampingRatio = 0.86f;
        stripVisual.StartAnimation("Translation.X", spring);
    }

    /// <summary>The pages follow the fingers during a sideways swipe; past the ends they resist.</summary>
    public void Drag(double travel)
    {
        var count = tabs.Tabs.Count;
        var offset = travel;
        if ((tabs.Index == 0 && travel > 0) || (tabs.Index >= count - 1 && travel < 0))
        {
            offset = travel * 0.3;
        }
        stripVisual.StopAnimation("Translation.X");
        stripVisual.Properties.InsertVector3("Translation", new Vector3((float)(-tabs.Index * pageWidth + offset), 0, 0));
    }

    /// <summary>Lets go of a swipe: on to the next or previous tab, or back.</summary>
    public void EndDrag(int? step)
    {
        if (step is { } s && tabs.Index + s >= 0 && tabs.Index + s < tabs.Tabs.Count)
        {
            tabs.SelectIndex(tabs.Index + s, animated: true);
        }
        else
        {
            ShowPage(true);
        }
    }
}
