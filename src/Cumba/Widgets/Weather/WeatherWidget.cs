using Cumba.Core.Localization;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Weather widget: the current weather where you are (Windows' location, rounded
/// to about 10 km) or for a place chosen in Settings, refreshed when shown, at most every
/// 15 minutes. Until there's a forecast it shows how to set it up.
/// </summary>
internal sealed class WeatherWidget : PanelWidget
{
    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly WeatherFeed feed;
    /// <summary>A coming day picked in the card; null shows now.</summary>
    private DateOnly? pickedDay;

    public static WidgetInfo Info { get; } = new(
        "weather", "Weather", "Current weather where you are, or for a place you choose", "cloud.sun",
        WidgetRegistry.Rgb(0x0A, 0x84, 0xFF), c => new WeatherWidget(c), Preferences.WeatherSettings.Build);

    public WeatherWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        feed = context.Services.Get<WeatherFeed>();
        feed.Changed += Render;
    }

    public override void Close()
    {
        feed.Changed -= Render;
        feed.SetOnScreen(this, false);
    }

    protected override void OnScreenChanged() => feed.SetOnScreen(this, IsOnScreen);

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        if (feed.Place is { } place && feed.Forecast is { } forecast)
        {
            if (pickedDay is { } day && !forecast.Days.Skip(1).Any(d => d.Date == day))
            {
                pickedDay = null;
            }
            Padding = new Thickness(0);
            Children.Add(WeatherCard.Build(look, strings, place, forecast, feed.UsesCurrentLocation, IsDetailed, pickedDay, day =>
            {
                pickedDay = day;
                Render();
            }));
            return;
        }
        Padding = new Thickness(Padding10);
        Children.Add(Setup(look));
    }

    /// <summary>The place and a spinner while loading, or what to do before there can be weather.</summary>
    private StackPanel Setup(PanelLook look)
    {
        var stack = new StackPanel { Spacing = 4 };
        if (feed.Place is { } place)
        {
            stack.Children.Add(Text(PanelLook.Caption, look.Secondary).With(place.Name));
            stack.Children.Add(feed.Failed ? Text(PanelLook.Caption, look.Secondary).With(strings["Weather is unavailable."]) : FeedWidgetParts.Spinner(look));
            return stack;
        }
        stack.Spacing = 6;
        stack.Children.Add(FeedWidgetParts.Header(look, SymbolMap.Glyph("cloud.sun", filled: true), strings["Weather"], ThemeLook.SystemBlue.ToColor()));
        if (!feed.UsesCurrentLocation)
        {
            stack.Children.Add(FeedWidgetParts.TextButton(look, strings["Choose a Place"], prominent: true, ShowSettings));
            return stack;
        }
        switch (feed.Access)
        {
            case LocationAccess.NotAsked:
                stack.Children.Add(FeedWidgetParts.TextButton(look, strings["Use My Location"], prominent: true, UseMyLocation));
                stack.Children.Add(ChooseCity(look));
                break;
            case LocationAccess.Denied:
                stack.Children.Add(FeedWidgetParts.Note(look, strings["Location access is off."]));
                stack.Children.Add(ChooseCity(look));
                break;
            default:
                if (feed.Failed)
                {
                    stack.Children.Add(FeedWidgetParts.Note(look, strings["Your location couldn't be found."]));
                    stack.Children.Add(ChooseCity(look));
                }
                else
                {
                    stack.Children.Add(FeedWidgetParts.Spinner(look));
                }
                break;
        }
        return stack;
    }

    private PanelButton ChooseCity(PanelLook look) => FeedWidgetParts.TextButton(look, strings["Choose a City"], prominent: false, ShowSettings);

    /// <summary>Settings at the Weather section: the city field, or the location switch.</summary>
    private void ShowSettings() => context.OpenSettings("widget.weather/weather-search,weather-location");

    /// <summary>
    /// As on the Mac, the prompt mustn't end up behind the panel: Settings comes forward
    /// first, then Windows asks.
    /// </summary>
    private void UseMyLocation()
    {
        context.OpenSettings("widget.weather/weather-location");
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, feed.RequestLocationAccess);
    }
}
