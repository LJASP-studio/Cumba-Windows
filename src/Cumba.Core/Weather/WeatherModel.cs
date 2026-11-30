using System.Globalization;
using System.Text.Json.Nodes;
using Cumba.Core.Themes;

namespace Cumba.Core.Weather;

/// <summary>A place the forecast is for: a city found by name, or the rounded location.</summary>
public sealed record WeatherPlace(string Name, string? Region, string? Country, double Latitude, double Longitude)
{
    /// <summary>"İstanbul, Türkiye": the name with its region and country, as the Mac shows it.</summary>
    public string Label => string.Join(", ", new[] { Name, Region, Country }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>As saved under "weather.place", with the Mac's field names.</summary>
    public JsonObject ToJson() => new()
    {
        ["name"] = Name,
        ["region"] = Region,
        ["country"] = Country,
        ["latitude"] = Latitude,
        ["longitude"] = Longitude,
    };

    /// <summary>A saved place; null when it's missing or broken.</summary>
    public static WeatherPlace? FromJson(JsonNode? node)
    {
        if (node is not JsonObject o
            || Text(o, "name") is not { Length: > 0 } name
            || Number(o, "latitude") is not { } latitude
            || Number(o, "longitude") is not { } longitude
            || latitude is < -90 or > 90
            || longitude is < -180 or > 180)
        {
            return null;
        }
        return new WeatherPlace(name, Text(o, "region"), Text(o, "country"), latitude, longitude);
    }

    private static string? Text(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static double? Number(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;
}

/// <summary>One hour of the forecast, at the hour's start.</summary>
public sealed record WeatherHour(DateTimeOffset Time, double Temperature, int Code, bool IsDay);

/// <summary>One day of the forecast, by the place's own calendar date.</summary>
public sealed record WeatherDay(DateOnly Date, double? High, double? Low, int Code);

/// <summary>The weather now, today's high and low, the coming hours and the next days.</summary>
/// <param name="Unit">"°C" or "°F", as Open-Meteo reports it.</param>
/// <param name="Hours">Every hour from the current one to the end of the last day.</param>
/// <param name="Days">Today and the next days.</param>
public sealed record WeatherForecast(
    double Temperature,
    double? High,
    double? Low,
    int Code,
    bool IsDay,
    string Unit,
    IReadOnlyList<WeatherHour> Hours,
    IReadOnlyList<WeatherDay> Days);

/// <summary>What the sky does, by the WMO code groups the Mac uses.</summary>
public enum WeatherKind
{
    Clear,
    PartlyCloudy,
    Cloudy,
    Fog,
    Drizzle,
    Rain,
    HeavyRain,
    Snow,
    Showers,
    Thunderstorm,
    Unknown,
}

/// <summary>A condition and its name (a Mac string key, e.g. "Partly cloudy").</summary>
public readonly record struct WeatherCondition(WeatherKind Kind, bool IsDay, string TextKey);

/// <summary>The Mac's rules for conditions, sky colors, rounding and refreshing.</summary>
public static class WeatherRules
{
    /// <summary>At most one forecast request this often, as on the Mac.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);

    public static WeatherCondition Condition(int code, bool isDay) => code switch
    {
        0 => new(WeatherKind.Clear, isDay, "Clear"),
        1 or 2 => new(WeatherKind.PartlyCloudy, isDay, "Partly cloudy"),
        3 => new(WeatherKind.Cloudy, isDay, "Cloudy"),
        45 or 48 => new(WeatherKind.Fog, isDay, "Fog"),
        51 or 53 or 55 or 56 or 57 => new(WeatherKind.Drizzle, isDay, "Drizzle"),
        61 or 63 or 66 => new(WeatherKind.Rain, isDay, "Rain"),
        65 or 67 => new(WeatherKind.HeavyRain, isDay, "Heavy rain"),
        71 or 73 or 75 or 77 or 85 or 86 => new(WeatherKind.Snow, isDay, "Snow"),
        80 or 81 or 82 => new(WeatherKind.Showers, isDay, "Showers"),
        95 or 96 or 99 => new(WeatherKind.Thunderstorm, isDay, "Thunderstorm"),
        _ => new(WeatherKind.Unknown, isDay, "Unknown"),
    };

    /// <summary>The card's sky, top to bottom, by condition and time of day (the Mac's colors).</summary>
    public static (HexColor Top, HexColor Bottom) Sky(int code, bool isDay) => (code, isDay) switch
    {
        ( >= 0 and <= 1, true) => (new(51, 122, 219), new(107, 168, 237)),
        ( >= 0 and <= 1, false) => (new(13, 23, 61), new(43, 59, 107)),
        ( >= 2 and <= 3 or >= 45 and <= 48, true) => (new(89, 120, 158), new(140, 166, 194)),
        ( >= 2 and <= 3 or >= 45 and <= 48, false) => (new(33, 43, 69), new(69, 82, 107)),
        ( >= 95 and <= 99, _) => (new(41, 43, 74), new(79, 82, 115)),
        ( >= 71 and <= 86, _) => (new(112, 135, 163), new(173, 191, 212)),
        (_, true) => (new(69, 92, 122), new(107, 133, 161)),
        _ => (new(28, 36, 54), new(56, 69, 92)),
    };

    /// <summary>One decimal place: about 11 km north to south, less east to west.</summary>
    public static double Round(double coordinate) => Math.Round(coordinate * 10, MidpointRounding.AwayFromZero) / 10;

    /// <summary>"18°": whole degrees, as the Mac writes them.</summary>
    public static string Degrees(double value) =>
        ((long)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "°";

    /// <summary>Whether a forecast fetched then is still fresh enough not to ask again.</summary>
    public static bool IsFresh(DateTimeOffset? fetchedAt, DateTimeOffset now) =>
        fetchedAt is { } at && now - at < RefreshInterval && now >= at;
}
