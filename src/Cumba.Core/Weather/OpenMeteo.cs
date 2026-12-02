using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Weather;

/// <summary>
/// Open-Meteo's forecast and geocoding (free, no key), as the Mac uses them: the addresses to
/// ask and how to read the answers. A forecast request carries only the coordinates and the
/// unit; a search carries the typed name and the app's language.
/// </summary>
public static class OpenMeteo
{
    public const string ForecastHost = "api.open-meteo.com";
    public const string SearchHost = "geocoding-api.open-meteo.com";

    /// <summary>Places a search returns at most, as on the Mac.</summary>
    public const int SearchResults = 5;

    public static Uri ForecastUri(WeatherPlace place, bool fahrenheit)
    {
        var latitude = place.Latitude.ToString("F4", CultureInfo.InvariantCulture);
        var longitude = place.Longitude.ToString("F4", CultureInfo.InvariantCulture);
        var unit = fahrenheit ? "fahrenheit" : "celsius";
        return new Uri(
            $"https://{ForecastHost}/v1/forecast?latitude={latitude}&longitude={longitude}"
            + "&current=temperature_2m,weather_code,is_day"
            + "&hourly=temperature_2m,weather_code,is_day"
            + "&daily=temperature_2m_max,temperature_2m_min,weather_code"
            + $"&forecast_days=6&timezone=auto&temperature_unit={unit}");
    }

    /// <param name="language">A two-letter language code, for the names of the places found.</param>
    public static Uri SearchUri(string query, string language)
    {
        var code = language.Split('-')[0];
        return new Uri(
            $"https://{SearchHost}/v1/search?name={Uri.EscapeDataString(query.Trim())}"
            + $"&count={SearchResults}&language={Uri.EscapeDataString(code)}&format=json");
    }

    /// <summary>
    /// One place by its GeoNames number, for its name in the app's language: what "Use My
    /// Location" shows. Only the number and the language go out, never the location.
    /// </summary>
    public static Uri PlaceUri(int id, string language)
    {
        var code = language.Split('-')[0];
        return new Uri(
            $"https://{SearchHost}/v1/get?id={id.ToString(CultureInfo.InvariantCulture)}"
            + $"&language={Uri.EscapeDataString(code)}&format=json");
    }

    /// <summary>The name in an answer to <see cref="PlaceUri"/>; null when there's none.</summary>
    public static string? ParsePlaceName(string json)
    {
        using var document = ParseDocument(json);
        return String(document.RootElement, "name") is { } name && name.Trim() is { Length: > 0 } trimmed ? trimmed : null;
    }

    /// <summary>Reads a forecast; FormatException when it has no current weather.</summary>
    public static WeatherForecast ParseForecast(string json)
    {
        using var document = ParseDocument(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("current", out var current)
            || Number(current, "temperature_2m") is not { } temperature
            || Number(current, "weather_code") is not { } currentCode)
        {
            throw new FormatException("The forecast has no current weather.");
        }
        // Times come in the place's local time without an offset.
        var offset = Offset(Number(root, "utc_offset_seconds"));
        var code = (int)currentCode;
        var now = Time(String(current, "time"), offset) ?? DateTimeOffset.MinValue;
        var currentHour = now == DateTimeOffset.MinValue ? now : now.AddSeconds(-3599);

        var hours = new List<WeatherHour>();
        if (Property(root, "hourly") is { } hourly && Property(hourly, "time") is { ValueKind: JsonValueKind.Array } times)
        {
            var temperatures = Property(hourly, "temperature_2m");
            var codes = Property(hourly, "weather_code");
            var isDay = Property(hourly, "is_day");
            for (var i = 0; i < times.GetArrayLength(); i++)
            {
                if (Time(StringAt(times, i), offset) is not { } time || time <= currentHour
                    || NumberAt(temperatures, i) is not { } hourTemperature || NumberAt(codes, i) is not { } hourCode)
                {
                    continue;
                }
                hours.Add(new WeatherHour(time, hourTemperature, (int)hourCode, NumberAt(isDay, i) is not { } day || day != 0));
            }
        }

        var days = new List<WeatherDay>();
        double? high = null;
        double? low = null;
        if (Property(root, "daily") is { } daily && Property(daily, "time") is { ValueKind: JsonValueKind.Array } dates)
        {
            var highs = Property(daily, "temperature_2m_max");
            var lows = Property(daily, "temperature_2m_min");
            var codes = Property(daily, "weather_code");
            high = NumberAt(highs, 0);
            low = NumberAt(lows, 0);
            for (var i = 0; i < dates.GetArrayLength(); i++)
            {
                if (!DateOnly.TryParseExact(StringAt(dates, i), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    continue;
                }
                days.Add(new WeatherDay(date, NumberAt(highs, i), NumberAt(lows, i), NumberAt(codes, i) is { } dayCode ? (int)dayCode : code));
            }
        }

        var unit = Property(root, "current_units") is { } units ? String(units, "temperature_2m") : null;
        return new WeatherForecast(
            temperature, high, low, code, Number(current, "is_day") is not { } currentIsDay || currentIsDay != 0,
            unit ?? "°", hours, days);
    }

    /// <summary>Places found by name; empty when there are none.</summary>
    public static IReadOnlyList<WeatherPlace> ParsePlaces(string json)
    {
        using var document = ParseDocument(json);
        var places = new List<WeatherPlace>();
        if (Property(document.RootElement, "results") is not { ValueKind: JsonValueKind.Array } results)
        {
            return places;
        }
        foreach (var result in results.EnumerateArray())
        {
            if (String(result, "name") is not { Length: > 0 } name
                || Number(result, "latitude") is not { } latitude
                || Number(result, "longitude") is not { } longitude)
            {
                continue;
            }
            var region = String(result, "admin1");
            places.Add(new WeatherPlace(name, region == name ? null : region, String(result, "country"), latitude, longitude));
        }
        return places;
    }

    private static JsonDocument ParseDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new FormatException("Not JSON.", e);
        }
    }

    /// <summary>The place's offset from UTC; whole minutes within ±14 hours, or none.</summary>
    private static TimeSpan Offset(double? seconds)
    {
        if (seconds is not { } s || Math.Abs(s) > 14 * 3600 || s % 60 != 0)
        {
            return TimeSpan.Zero;
        }
        return TimeSpan.FromSeconds(s);
    }

    private static DateTimeOffset? Time(string? text, TimeSpan offset) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), offset)
            : null;

    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static double? Number(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var d) ? d : null;

    private static string? String(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static double? NumberAt(JsonElement? array, int index) =>
        array is { ValueKind: JsonValueKind.Array } a && index < a.GetArrayLength() && a[index] is { ValueKind: JsonValueKind.Number } value
            && value.TryGetDouble(out var d) ? d : null;

    private static string? StringAt(JsonElement array, int index) =>
        index < array.GetArrayLength() && array[index] is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
