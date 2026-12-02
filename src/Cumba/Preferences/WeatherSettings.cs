using System.Text.Json.Nodes;
using Cumba.Core.Weather;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Preferences;

/// <summary>
/// Settings > Widgets > Weather, as on the Mac: Windows' location (with access asked from
/// here, where the prompt shows over a normal window) or a city found by name.
/// </summary>
internal static class WeatherSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var settings = c.Model.Settings;
        var place = WeatherPlace.FromJson(settings.GetNode(WeatherFeed.PlaceKey));
        var usesCurrent = settings.GetFlag(WeatherFeed.CurrentLocationKey, place is null);
        var toggle = SettingsUi.Toggle(usesCurrent, on =>
        {
            c.Edit(() => c.Model.Update(s => s.WithValue(WeatherFeed.CurrentLocationKey, on), ModelChange.Widgets));
            c.Rebuild("weather-location");
        });
        AutomationProperties.SetAutomationId(toggle, "weather-location");
        yield return SettingsUi.Card(c.L("Use my current location"), toggle);
        if (usesCurrent)
        {
            yield return CurrentLocation(c);
        }
        else
        {
            if (place is not null)
            {
                yield return ChosenPlace(c, place);
            }
            yield return Search(c);
        }
        var note = SettingsUi.Secondary(c.L("win-weather-privacy-2"));
        note.Margin = new Thickness(1, 4, 0, 0);
        yield return note;
    }

    private static Border CurrentLocation(WidgetSettingsContext c)
    {
        switch (WeatherLocation.Access(c.Model))
        {
            case LocationAccess.Allowed:
                return SettingsUi.Card(c.L("My Location"), new FontIcon
                {
                    FontFamily = new FontFamily(SymbolMap.FontFamily),
                    Glyph = "",
                    FontSize = 16,
                });
            case LocationAccess.Denied:
                var open = new Button { Content = c.L("Open Privacy Settings") };
                open.Click += (_, _) => WeatherLocation.OpenPrivacySettings();
                return SettingsUi.Card(c.L("Location access is off for Cumba."), open);
            default:
                var allow = new Button { Content = c.L("Allow Location Access…") };
                AutomationProperties.SetAutomationId(allow, "weather-allow");
                allow.Click += async (_, _) =>
                {
                    allow.IsEnabled = false;
                    await WeatherLocation.RequestAccessAsync(c.Model);
                    c.Rebuild("weather-location");
                };
                return SettingsUi.Card(c.L("Location"), allow);
        }
    }

    private static Border ChosenPlace(WidgetSettingsContext c, WeatherPlace place)
    {
        var remove = new Button { Content = c.L("Remove") };
        AutomationProperties.SetAutomationId(remove, "weather-remove");
        remove.Click += (_, _) =>
        {
            c.Edit(() => c.Model.Update(s => s.WithValue(WeatherFeed.PlaceKey, (JsonNode?)null), ModelChange.Widgets));
            c.Rebuild("weather-search");
        };
        var card = SettingsUi.Card(place.Label, remove);
        return card;
    }

    /// <summary>A city field, Search, and the places found as links; picking one keeps it.</summary>
    private static Border Search(WidgetSettingsContext c)
    {
        var field = new TextBox { PlaceholderText = c.L("City"), MaxLength = 100 };
        AutomationProperties.SetName(field, c.L("City"));
        AutomationProperties.SetAutomationId(field, "weather-search");
        var search = new Button { Content = c.L("Search"), IsEnabled = false };
        var results = new StackPanel { Spacing = 2 };
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(field);
        Grid.SetColumn(search, 1);
        row.Children.Add(search);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(row);
        stack.Children.Add(results);

        var searching = false;
        async void Run()
        {
            var text = field.Text.Trim();
            if (text.Length == 0 || searching)
            {
                return;
            }
            searching = true;
            search.IsEnabled = false;
            results.Children.Clear();
            try
            {
                foreach (var found in await WeatherFeed.SearchAsync(text, c.Model.Strings.Language))
                {
                    var link = new HyperlinkButton { Content = found.Label, Padding = new Thickness(0, 2, 0, 2) };
                    link.Click += (_, _) =>
                    {
                        c.Edit(() => c.Model.Update(
                            s => s.WithValue(WeatherFeed.PlaceKey, found.ToJson()).WithValue(WeatherFeed.CurrentLocationKey, false),
                            ModelChange.Widgets));
                        c.Rebuild("weather-search");
                    };
                    results.Children.Add(link);
                }
            }
            catch (Exception e)
            {
                Log.Write($"weather search failed: {FeedHttp.Describe(e)}");
                results.Children.Add(SettingsUi.Secondary(c.L("The search didn't work. Check your connection.")));
            }
            searching = false;
            search.IsEnabled = field.Text.Trim().Length > 0;
        }

        field.TextChanged += (_, _) => search.IsEnabled = !searching && field.Text.Trim().Length > 0;
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                Run();
            }
        };
        search.Click += (_, _) => Run();
        return SettingsUi.Box(stack);
    }
}
