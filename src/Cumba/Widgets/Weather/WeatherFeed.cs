using Cumba.Core.Weather;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// The weather for the Weather widget, on the UI thread: where (Windows' location, rounded,
/// or a place chosen in Settings) and the forecast from Open-Meteo. Nothing goes out until a
/// Weather widget is on screen, and then at most every 15 minutes, as on the Mac. Created at
/// start, idle until then.
/// </summary>
internal sealed class WeatherFeed
{
    public const string PlaceKey = "weather.place";
    public const string CurrentLocationKey = "weather.usesCurrentLocation";

    /// <summary>After a failed request the next try waits this long, so an offline panel doesn't keep asking.</summary>
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly HashSet<object> viewers = [];
    private DateTimeOffset? fetchedAt;
    private DateTimeOffset? failedAt;
    private int generation;
    private bool loading;

    public WeatherFeed(DispatcherQueue queue, AppModel model)
    {
        this.queue = queue;
        this.model = model;
        ReadSettings();
        model.Changed += OnModelChanged;
        WeatherLocation.AccessChanged += () => queue.Post("weather location access", OnAccessChanged);
    }

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>Follows Windows' location instead of <see cref="ChosenPlace"/>; on unless a place was chosen.</summary>
    public bool UsesCurrentLocation { get; private set; }

    public WeatherPlace? ChosenPlace { get; private set; }

    /// <summary>Windows' rounded location, named after the nearest place, or "My Location" when none is near.</summary>
    public WeatherPlace? CurrentPlace { get; private set; }

    public LocationAccess Access { get; private set; } = LocationAccess.NotAsked;

    public WeatherForecast? Forecast { get; private set; }

    public bool Failed { get; private set; }

    /// <summary>The place the forecast is for.</summary>
    public WeatherPlace? Place => UsesCurrentLocation ? CurrentPlace : ChosenPlace;

    /// <summary>A widget view came on screen or left it; the first one on screen refreshes a stale forecast.</summary>
    public void SetOnScreen(object viewer, bool onScreen)
    {
        if (!(onScreen ? viewers.Add(viewer) : viewers.Remove(viewer)) || !onScreen || viewers.Count != 1)
        {
            return;
        }
        var access = WeatherLocation.Access(model);
        if (access != Access)
        {
            Access = access;
            // Drawn before the access was known: the loading place, not the setup buttons.
            Changed?.Invoke();
        }
        var now = DateTimeOffset.Now;
        if (loading || WeatherRules.IsFresh(fetchedAt, now) || (failedAt is { } failed && now - failed < RetryAfterFailure && now >= failed))
        {
            return;
        }
        Refresh();
    }

    /// <summary>From the panel's "Use My Location": Settings opens first, so Windows' prompt shows over a normal window.</summary>
    public async void RequestLocationAccess()
    {
        try
        {
            // The answer arrives through AccessChanged; turning the location on reloads too.
            await WeatherLocation.RequestAccessAsync(model);
            if (!UsesCurrentLocation)
            {
                model.Update(s => s.WithValue(CurrentLocationKey, true), ModelChange.Widgets);
            }
        }
        catch (Exception e)
        {
            Log.Write($"weather location request failed: {e.GetType().Name}");
        }
    }

    private void ReadSettings()
    {
        var settings = model.Settings;
        ChosenPlace = WeatherPlace.FromJson(settings.GetNode(PlaceKey));
        UsesCurrentLocation = settings.GetFlag(CurrentLocationKey, ChosenPlace is null);
    }

    private void OnModelChanged(ModelChange what)
    {
        if ((what & ModelChange.Widgets) == 0)
        {
            return;
        }
        var place = ChosenPlace;
        var usesCurrent = UsesCurrentLocation;
        ReadSettings();
        if (place != ChosenPlace || usesCurrent != UsesCurrentLocation)
        {
            Reload();
        }
    }

    private void OnAccessChanged()
    {
        var access = WeatherLocation.Access(model);
        if (access == Access)
        {
            return;
        }
        Access = access;
        if (!UsesCurrentLocation)
        {
            Changed?.Invoke();
            return;
        }
        if (viewers.Count > 0)
        {
            Reload();
        }
        else
        {
            fetchedAt = null;
            failedAt = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Forgets the forecast and, while on screen, fetches again.</summary>
    private void Reload()
    {
        generation++;
        loading = false;
        Forecast = null;
        fetchedAt = null;
        failedAt = null;
        Failed = false;
        Changed?.Invoke();
        if (viewers.Count > 0)
        {
            Refresh();
        }
    }

    private async void Refresh()
    {
        var run = ++generation;
        loading = true;
        try
        {
            if (UsesCurrentLocation)
            {
                Access = WeatherLocation.Access(model);
                if (Access != LocationAccess.Allowed)
                {
                    Finish(run, failed: false);
                    return;
                }
                var fix = await WeatherLocation.ApproximateAsync();
                if (run != generation)
                {
                    return;
                }
                Access = WeatherLocation.Access(model);
                if (fix is not { } location)
                {
                    Finish(run, failed: true);
                    return;
                }
                // The name is looked up only when the rounded location moved, as on the Mac.
                if (CurrentPlace is not { } current || current.Latitude != location.Latitude || current.Longitude != location.Longitude)
                {
                    var name = await WeatherPlaceName.FindAsync(location.ExactLatitude, location.ExactLongitude, model.Strings.Language);
                    if (run != generation)
                    {
                        return;
                    }
                    CurrentPlace = new WeatherPlace(name ?? model.Strings["My Location"], null, null, location.Latitude, location.Longitude);
                }
            }
            if (Place is not { } place)
            {
                Finish(run, failed: UsesCurrentLocation);
                return;
            }
            var fahrenheit = WeatherNative.UsesFahrenheit();
            var uri = OpenMeteo.ForecastUri(place, fahrenheit);
            var forecast = await Task.Run(async () => OpenMeteo.ParseForecast(await FeedHttp.GetStringAsync(uri, 1024 * 1024)));
            if (run != generation)
            {
                return;
            }
            Forecast = forecast;
            fetchedAt = DateTimeOffset.Now;
            Finish(run, failed: false);
        }
        catch (Exception e)
        {
            Log.Write($"weather request failed: {FeedHttp.Describe(e)}");
            Finish(run, failed: true);
        }
    }

    private void Finish(int run, bool failed)
    {
        if (run != generation)
        {
            return;
        }
        loading = false;
        Failed = failed;
        failedAt = failed ? DateTimeOffset.Now : null;
        Changed?.Invoke();
    }

    /// <summary>Places found by name, for Settings; the typed name goes to Open-Meteo's geocoding.</summary>
    public static async Task<IReadOnlyList<WeatherPlace>> SearchAsync(string query, string language)
    {
        var trimmed = query.Trim();
        if (trimmed.Length == 0)
        {
            return [];
        }
        var uri = OpenMeteo.SearchUri(trimmed.Length > 100 ? trimmed[..100] : trimmed, language);
        return await Task.Run(async () => OpenMeteo.ParsePlaces(await FeedHttp.GetStringAsync(uri, 256 * 1024)));
    }
}
