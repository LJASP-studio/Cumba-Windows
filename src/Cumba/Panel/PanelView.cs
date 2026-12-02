using System.Numerics;
using Cumba.Core.Notch;
using Cumba.Shell;
using Cumba.Widgets;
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
/// and the tabs at the bottom in the "In the Panel" style. Pages slide sideways. The widget
/// gallery or the tab editor can take the page's place until Done, as on the Mac.
/// </summary>
internal sealed partial class PanelView : Grid
{
    private const double SidePadding = 28;

    private readonly AppModel model;
    private readonly TabState tabs;
    private readonly WidgetPages pages;
    private readonly Grid band = new();
    private readonly Grid pager = new();
    /// <summary>A pending agent request shown in place of the tab (the Mac's permission banner).</summary>
    private readonly Border banner = new()
    {
        Margin = new Thickness(0, 8, 0, 0),
        Padding = new Thickness(10),
        CornerRadius = new CornerRadius(14),
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(31, 0xFF, 0x9F, 0x0A)),
        Visibility = Visibility.Collapsed,
    };
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal };
    private readonly InPanelTabBar topBar;
    private readonly InPanelTabBar bottomBar;
    private readonly PanelButton pin;
    private readonly FontIcon pinIcon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };
    private readonly Visual stripVisual;
    private readonly List<FrameworkElement> pageElements = [];
    private IReadOnlyList<double> pageWidths = [];
    private bool isOpen;
    private readonly Agents.AgentService? agents;
    private PanelLook? look;
    private Agents.AgentRequestCard? bannerCard;

    public PanelView(AppModel model, TabState tabs, WidgetContext widgets)
    {
        this.model = model;
        this.tabs = tabs;
        pages = new WidgetPages(widgets, model.Strings);
        agents = widgets.Services.Find<Agents.AgentService>();
        if (agents is not null)
        {
            agents.Changed += UpdateBanner;
        }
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
        band.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bandActions = new TabActions(ToggleMode) { Margin = new Thickness(0, 0, 4, 0) };
        topActions = new TabActions(ToggleMode);
        bottomActions = new TabActions(ToggleMode);
        topBar = new InPanelTabBar(tabs, topActions) { HorizontalAlignment = HorizontalAlignment.Left };
        band.Children.Add(topBar);
        pin = new PanelButton(pinIcon) { VerticalAlignment = VerticalAlignment.Center };
        pin.Click += () => PinToggled?.Invoke();
        SetColumn(pin, 2);
        band.Children.Add(pin);
        done = new PanelButton(doneLabel, size: 24) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        done.Click += () => SetMode(PanelMode.Tab);
        gallery = new PanelGallery(model);
        editor = new PanelTabEditor(model, tabs);
        ContentLayer.Children.Add(band);

        pager.Margin = new Thickness(0, 8, 0, 0);
        pager.Children.Add(strip);
        pager.SizeChanged += (_, e) => pager.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        SetRow(pager, 1);
        ContentLayer.Children.Add(pager);
        SetRow(modeHost, 1);
        ContentLayer.Children.Add(modeHost);
        SetRow(banner, 1);
        ContentLayer.Children.Add(banner);

        bottomBar = new InPanelTabBar(tabs, bottomActions) { HorizontalAlignment = HorizontalAlignment.Center, Height = NotchGeometry.BottomTabBarHeight };
        SetRow(bottomBar, 2);
        ContentLayer.Children.Add(bottomBar);

        ElementCompositionPreview.SetIsTranslationEnabled(strip, true);
        stripVisual = ElementCompositionPreview.GetElementVisual(strip);
        tabs.Changed += animated =>
        {
            ShowPage(animated);
            UpdateOnScreen();
            UpdateBanner();
            FollowTab();
        };
        SetUpModes();
    }

    /// <summary>Behind the content; fades in on its own when the panel opens.</summary>
    public Grid SceneryLayer { get; }

    /// <summary>Everything else; materializes once the shape is mostly open.</summary>
    public Grid ContentLayer { get; }

    public event Action? PinToggled;

    public void SetPinned(bool pinned)
    {
        pin.Role = PanelRole.Toggle;
        pin.IsSelected = pinned;
        pinIcon.Glyph = SymbolMap.Glyph("pin", pinned);
        pin.Label = model.Strings[pinned ? "Unpin panel" : "Pin panel"];
    }

    /// <summary>Lays the panel out again for the theme, the panel size and the tabs.</summary>
    /// <param name="widths">Each tab's page width: the panel's width for it, less the padding.</param>
    public void Refresh(PanelLook newLook, NotchGeometry geometry, IReadOnlyList<double> widths)
    {
        Width = geometry.OpenSize.Width;
        Height = geometry.OpenSize.Height;
        var style = geometry.TabBarStyle;
        var inPanel = geometry.ShowsTabBar && style == TabBarStyle.InPanel;
        barOnTop = geometry.ShowsTabBar && style == TabBarStyle.Top;
        barAtBottom = inPanel;
        ContentLayer.Padding = new Thickness(SidePadding, 0, SidePadding, inPanel ? 4 : 14);
        band.Height = geometry.ClosedSize.Height;
        pinIcon.FontSize = newLook.Size(PanelLook.Body);
        pinIcon.Foreground = newLook.Foreground;
        topBar.Refresh(newLook, model);
        bottomBar.Refresh(newLook, model);
        RefreshModes(newLook);
        SetPinned(pin.IsSelected);

        pageWidths = widths;
        strip.Children.Clear();
        pageElements.Clear();
        foreach (var page in pages.Build(tabs.Tabs, newLook, widths))
        {
            strip.Children.Add(page);
            pageElements.Add(page);
        }
        PanelScenery.Fill(SceneryLayer, model, geometry);
        ShowPage(false);
        UpdateOnScreen();
        look = newLook;
        bannerCard = null;
        UpdateBanner();
    }

    /// <summary>Raised when a widget's preferred height may have changed.</summary>
    public event Action? HeightsChanged
    {
        add => pages.HeightsChanged += value;
        remove => pages.HeightsChanged -= value;
    }

    /// <summary>The tallest a widget of a tab needs at a page width; null when none asks.</summary>
    public double? PreferredContentHeight(int tabIndex, double pageWidth) =>
        tabIndex >= 0 && tabIndex < tabs.Tabs.Count ? pages.PreferredContentHeight(tabs.Tabs[tabIndex], pageWidth) : null;

    /// <summary>A request's natural height at a page width, below the gap over it; null without one.</summary>
    public double? BannerHeight(double pageWidth)
    {
        if (banner.Child is null)
        {
            return null;
        }
        banner.Measure(new Windows.Foundation.Size(Math.Max(1, pageWidth), double.PositiveInfinity));
        return banner.DesiredSize.Height - banner.Margin.Top;
    }

    /// <summary>Whether a request covers the tab; swipes between tabs stop while it does.</summary>
    public bool ShowsBanner => banner.Child is not null;

    /// <summary>The open tab's widgets show (no gallery, editor or request): the panel takes the tab's width then.</summary>
    public bool ShowsTab => Mode == PanelMode.Tab && !ShowsBanner;

    /// <summary>A request came or went, so the panel's width may change.</summary>
    public event Action? ShowsTabChanged;

    /// <summary>
    /// A new width for the open panel (another tab, a mode, a request): the pages take their
    /// tabs' widths and the strip slides to the open one.
    /// </summary>
    public void Resize(NotchGeometry geometry, IReadOnlyList<double> widths, bool animated)
    {
        Width = geometry.OpenSize.Width;
        Height = geometry.OpenSize.Height;
        pageWidths = widths;
        for (var i = 0; i < pageElements.Count && i < widths.Count; i++)
        {
            pageElements[i].Width = widths[i];
        }
        PanelScenery.Fill(SceneryLayer, model, geometry);
        ShowPage(animated);
    }

    /// <summary>Where a page starts in the strip: the widths of the pages before it.</summary>
    private double PageOffset(int index)
    {
        var offset = 0.0;
        for (var i = 0; i < index && i < pageWidths.Count; i++)
        {
            offset += pageWidths[i];
        }
        return offset;
    }

    /// <summary>Shows an agent's request in place of the open tab, or the tab again for null.</summary>
    public void ShowBanner(UIElement? card)
    {
        if (ReferenceEquals(banner.Child, card))
        {
            return;
        }
        var had = ShowsBanner;
        banner.Child = card;
        banner.Visibility = card is null ? Visibility.Collapsed : Visibility.Visible;
        ApplyMode();
        if (had != ShowsBanner)
        {
            ShowsTabChanged?.Invoke();
        }
    }

    /// <summary>The panel opened or closed.</summary>
    public void SetOpen(bool open)
    {
        isOpen = open;
        if (!open)
        {
            SetMode(PanelMode.Tab);
        }
        UpdateOnScreen();
        if (open)
        {
            bannerCard?.Rearm();
        }
    }

    /// <summary>
    /// As on the Mac, the oldest pending agent request covers the tab unless the tab already
    /// shows the agents widget, which has the same card.
    /// </summary>
    private void UpdateBanner()
    {
        var request = agents?.Pending.FirstOrDefault();
        if (agents is null || request is null || look is null || tabs.Current?.Widgets.Contains(Agents.AgentsWidget.Info.Kind) == true)
        {
            bannerCard = null;
            ShowBanner(null);
            return;
        }
        var waiting = agents.Pending.Count - 1;
        if (bannerCard?.Request.Id != request.Id)
        {
            var service = agents;
            bannerCard = new Agents.AgentRequestCard(request, waiting, look, model.Strings, decision => service.Answer(request, decision), compact: false);
        }
        else
        {
            bannerCard.SetWaiting(waiting);
        }
        ShowBanner(bannerCard);
    }

    private void UpdateOnScreen() =>
        pages.SetOnScreen(isOpen, tabs.Current?.Id);

    private void ShowPage(bool animated)
    {
        var x = (float)-PageOffset(tabs.Index);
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
        stripVisual.Properties.InsertVector3("Translation", new Vector3((float)(-PageOffset(tabs.Index) + offset), 0, 0));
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
