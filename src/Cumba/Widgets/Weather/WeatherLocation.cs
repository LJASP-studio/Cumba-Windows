using System.Globalization;
using Cumba.Core.Weather;
using Cumba.Shell;
using Windows.Devices.Geolocation;
using Windows.Security.Authorization.AppCapabilityAccess;

namespace Cumba.Widgets;

internal enum LocationAccess
{
    NotAsked,
    Allowed,
    Denied,
}

/// <summary>
/// Windows' approximate location for the weather, through its location service. Asks for
/// access only from a click (Windows shows its prompt once); coordinates are rounded to
/// about 10 km before anything uses them, and never logged. --fake-location lat,lon stands
/// in for the location service in the VM.
/// </summary>
internal static class WeatherLocation
{
    /// <summary>Set once the user has answered Windows' prompt through Cumba (Windows-only key).</summary>
    public const string AskedKey = "weather.locationAsked";

    private static readonly (double Latitude, double Longitude)? Fake = ParseFake(LaunchOptions.Current.FakeLocation);
    private static LocationAccess? answer;
    private static AppCapability? capability;

    /// <summary>The user answered the prompt or changed access in Windows' Settings; may come on any thread.</summary>
    public static event Action? AccessChanged;

    /// <summary>Where access stands, without asking.</summary>
    public static LocationAccess Access(AppModel model)
    {
        if (Fake is not null)
        {
            return LocationAccess.Allowed;
        }
        try
        {
            if (capability is null)
            {
                capability = AppCapability.Create("location");
                capability.AccessChanged += (_, _) => AccessChanged?.Invoke();
            }
            switch (capability.CheckAccess())
            {
                case AppCapabilityAccessStatus.Allowed:
                    return LocationAccess.Allowed;
                case AppCapabilityAccessStatus.DeniedByUser or AppCapabilityAccessStatus.DeniedBySystem:
                    return LocationAccess.Denied;
                case AppCapabilityAccessStatus.UserPromptRequired:
                    return LocationAccess.NotAsked;
            }
        }
        catch (Exception e)
        {
            Log.Write($"location access check unavailable: {e.GetType().Name}");
        }
        // Without an answer from Windows (an app without a package): what the prompt said, or
        // "allowed, try it" once the user has been through it.
        return answer ?? (model.Settings.GetFlag(AskedKey, false) ? LocationAccess.Allowed : LocationAccess.NotAsked);
    }

    /// <summary>
    /// Asks Windows for access, showing its prompt the first time. Call it on the UI thread
    /// from a click in a normal window (Settings), so the prompt isn't hidden behind the panel.
    /// </summary>
    public static async Task<LocationAccess> RequestAccessAsync(AppModel model)
    {
        if (Fake is not null)
        {
            return LocationAccess.Allowed;
        }
        try
        {
            var status = await Geolocator.RequestAccessAsync();
            answer = status switch
            {
                GeolocationAccessStatus.Allowed => LocationAccess.Allowed,
                GeolocationAccessStatus.Denied => LocationAccess.Denied,
                _ => null,
            };
            Log.Write($"location access {status}");
        }
        catch (Exception e)
        {
            Log.Write($"location access request failed: {e.GetType().Name}");
        }
        model.Update(s => s.WithValue(AskedKey, true), ModelChange.Widgets);
        AccessChanged?.Invoke();
        return Access(model);
    }

    /// <summary>One approximate fix; null without access or within 20 seconds.</summary>
    public static async Task<LocationFix?> ApproximateAsync()
    {
        if (Fake is { } fake)
        {
            return LocationFix.From(fake.Latitude, fake.Longitude);
        }
        try
        {
            // A few kilometers is plenty; Windows can answer from Wi-Fi or IP instead of GPS.
            var locator = new Geolocator { DesiredAccuracyInMeters = 3000 };
            var position = await locator.GetGeopositionAsync(TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(20));
            var point = position.Coordinate.Point.Position;
            return LocationFix.From(point.Latitude, point.Longitude);
        }
        catch (UnauthorizedAccessException)
        {
            answer = LocationAccess.Denied;
            return null;
        }
        catch (Exception e)
        {
            Log.Write($"location fix failed: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Windows' Settings > Privacy & security > Location.</summary>
    public static void OpenPrivacySettings() => FeedWidgetParts.Open(new Uri("ms-settings:privacy-location"));

    private static (double, double)? ParseFake(string? text)
    {
        var parts = text?.Split(',');
        return parts is { Length: 2 }
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
            && Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180
                ? (latitude, longitude)
                : null;
    }
}

/// <summary>
/// A location fix. Latitude and Longitude are rounded to one decimal (about 10 km), the only
/// form that leaves the PC; the point as Windows gave it is kept to find the nearest place on
/// this PC, so the name is where you are and not where the rounding lands.
/// </summary>
internal readonly record struct LocationFix(double Latitude, double Longitude, double ExactLatitude, double ExactLongitude)
{
    public static LocationFix From(double latitude, double longitude) =>
        new(WeatherRules.Round(latitude), WeatherRules.Round(longitude), latitude, longitude);
}
