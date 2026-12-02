using Cumba.Core.Weather;

namespace Cumba.Core.Tests;

public static class WeatherTests
{
    private const string Forecast = """
        {"latitude":41.0,"longitude":29.0,"utc_offset_seconds":10800,
         "current_units":{"time":"iso8601","temperature_2m":"°C"},
         "current":{"time":"2026-11-30T14:15","temperature_2m":18.4,"weather_code":2,"is_day":1},
         "hourly":{"time":["2026-11-30T13:00","2026-11-30T14:00","2026-11-30T15:00","2026-11-30T16:00","2026-11-30T17:00"],
                   "temperature_2m":[17.9,18.4,null,16.0,15.2],"weather_code":[2,2,3,3,61],"is_day":[1,1,1,0,0]},
         "daily":{"time":["2026-11-30","2026-12-01"],"temperature_2m_max":[21.2,19.0],"temperature_2m_min":[12.7,11.9],"weather_code":[2,61]}}
        """;

    [Test]
    public static void ReadsTheForecastFromTheCurrentHourOn()
    {
        var forecast = OpenMeteo.ParseForecast(Forecast);
        Expect.Near(18.4, forecast.Temperature);
        Expect.Equal<double?>(21.2, forecast.High);
        Expect.Equal<double?>(12.7, forecast.Low);
        Expect.Equal(2, forecast.Code);
        Expect.True(forecast.IsDay);
        Expect.Equal("°C", forecast.Unit);
        // 13:00 is before the current hour and 15:00 has no temperature.
        Expect.Equal(3, forecast.Hours.Count);
        Expect.Equal(new DateTimeOffset(2026, 11, 30, 11, 0, 0, TimeSpan.Zero), forecast.Hours[0].Time);
        Expect.Equal(TimeSpan.FromHours(3), forecast.Hours[0].Time.Offset);
        Expect.Near(16.0, forecast.Hours[1].Temperature);
        Expect.False(forecast.Hours[1].IsDay);
        Expect.Equal(2, forecast.Days.Count);
        Expect.Equal(new DateOnly(2026, 12, 1), forecast.Days[1].Date);
        Expect.Equal(61, forecast.Days[1].Code);
        Expect.Equal<double?>(11.9, forecast.Days[1].Low);
    }

    [Test]
    public static void AForecastWithoutCurrentWeatherIsRefused()
    {
        Expect.Throws<FormatException>(() => OpenMeteo.ParseForecast("{}"));
        Expect.Throws<FormatException>(() => OpenMeteo.ParseForecast("not json"));
    }

    [Test]
    public static void ReadsPlacesAndDropsARegionNamedLikeTheCity()
    {
        var places = OpenMeteo.ParsePlaces("""
            {"results":[{"name":"İstanbul","latitude":41.01384,"longitude":28.94966,"country":"Türkiye","admin1":"İstanbul"},
                        {"name":"Springfield","latitude":39.8,"longitude":-89.64,"country":"United States","admin1":"Illinois"},
                        {"name":"Broken"}]}
            """);
        Expect.Equal(2, places.Count);
        Expect.Equal("İstanbul, Türkiye", places[0].Label);
        Expect.Equal("Springfield, Illinois, United States", places[1].Label);
        Expect.Equal(0, OpenMeteo.ParsePlaces("{}").Count);
    }

    [Test]
    public static void RequestsCarryOnlyTheCoordinates()
    {
        var uri = OpenMeteo.ForecastUri(new WeatherPlace("Secret Town", null, null, 41.0138, 28.9497), fahrenheit: false);
        Expect.Equal(OpenMeteo.ForecastHost, uri.Host);
        Expect.Equal(Uri.UriSchemeHttps, uri.Scheme);
        Expect.True(uri.Query.Contains("latitude=41.0138", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("temperature_unit=celsius", StringComparison.Ordinal));
        Expect.False(uri.AbsoluteUri.Contains("Secret", StringComparison.Ordinal));
        Expect.True(OpenMeteo.ForecastUri(new WeatherPlace("X", null, null, 1, 2), fahrenheit: true).Query.Contains("fahrenheit", StringComparison.Ordinal));
    }

    [Test]
    public static void SearchEscapesTheNameAndSendsTheLanguage()
    {
        var uri = OpenMeteo.SearchUri(" São Paulo&x=1 ", "es-419");
        Expect.Equal(OpenMeteo.SearchHost, uri.Host);
        Expect.True(uri.AbsoluteUri.Contains("name=S%C3%A3o%20Paulo%26x%3D1", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("language=es", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("count=5", StringComparison.Ordinal));
    }

    [Test]
    public static void EveryWeatherCodeHasACondition()
    {
        foreach (var code in new[] { 0, 1, 2, 3, 45, 48, 51, 61, 65, 71, 80, 95, 99 })
        {
            Expect.True(WeatherRules.Condition(code, true).Kind != WeatherKind.Unknown, $"code {code}");
        }
        Expect.Equal(new WeatherCondition(WeatherKind.Unknown, true, "Unknown"), WeatherRules.Condition(1234, true));
        Expect.Equal("Partly cloudy", WeatherRules.Condition(2, false).TextKey);
        Expect.Equal(WeatherKind.HeavyRain, WeatherRules.Condition(65, true).Kind);
    }

    [Test]
    public static void SkyColorsFollowTheMac()
    {
        Expect.Equal(new Themes.HexColor(51, 122, 219), WeatherRules.Sky(0, true).Top);
        Expect.Equal(new Themes.HexColor(13, 23, 61), WeatherRules.Sky(1, false).Top);
        Expect.Equal(new Themes.HexColor(89, 120, 158), WeatherRules.Sky(45, true).Top);
        Expect.Equal(new Themes.HexColor(41, 43, 74), WeatherRules.Sky(95, false).Top);
        // The Mac's snow range takes in showers too.
        Expect.Equal(new Themes.HexColor(112, 135, 163), WeatherRules.Sky(80, true).Top);
        Expect.Equal(new Themes.HexColor(28, 36, 54), WeatherRules.Sky(61, false).Top);
    }

    [Test]
    public static void TheLocationIsRoundedToAboutTenKilometers()
    {
        Expect.Near(41.0, WeatherRules.Round(41.0138));
        Expect.Near(28.9, WeatherRules.Round(28.9497));
        Expect.Near(-0.1, WeatherRules.Round(-0.05));
    }

    [Test]
    public static void DegreesAreWholeNumbers()
    {
        Expect.Equal("18°", WeatherRules.Degrees(18.4));
        Expect.Equal("3°", WeatherRules.Degrees(2.5));
        Expect.Equal("-1°", WeatherRules.Degrees(-0.6));
    }

    [Test]
    public static void AChosenPlaceSurvivesSettings()
    {
        var place = new WeatherPlace("İzmir", "İzmir", "Türkiye", 38.4, 27.1);
        Expect.Equal(place, WeatherPlace.FromJson(place.ToJson()));
        Expect.Equal<WeatherPlace?>(null, WeatherPlace.FromJson(null));
        Expect.Equal<WeatherPlace?>(null, WeatherPlace.FromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"name":"X","latitude":95,"longitude":0}""")));
        Expect.Equal<WeatherPlace?>(null, WeatherPlace.FromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"name":"","latitude":1,"longitude":0}""")));
    }

    [Test]
    public static void AForecastStaysFreshForFifteenMinutes()
    {
        var at = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        Expect.True(WeatherRules.IsFresh(at, at.AddMinutes(14)));
        Expect.False(WeatherRules.IsFresh(at, at.AddMinutes(15)));
        Expect.False(WeatherRules.IsFresh(null, at));
        // A clock set back doesn't keep an old forecast forever.
        Expect.False(WeatherRules.IsFresh(at, at.AddMinutes(-1)));
    }

    // Part of the bundled list's shape: GeoNames numbers, positions, populations and names.
    private const string Places = "745044\t41.01384\t28.94966\t15701602\tIstanbul\n"
        + "738329\t41.02274\t29.01366\t524452\tÜsküdar\n"
        + "6947637\t40.9833\t29.1167\t361615\tAtaşehir\n"
        + "broken line without tabs\n"
        + "x\t40.9\t29.1\t1\tNot a number\n"
        + "2650225\t55.95206\t-3.19648\t514990\tEdinburgh\n"
        + "2198148\t-16.8\t179.97\t0\tTaveuni\n";

    [Test]
    public static void InsideABigCityItsNameWinsOverTheNearestDistrict()
    {
        // Kadıköy isn't in GeoNames' list: Üsküdar's point is 3.6 km away, Istanbul's 6.8 km.
        var near = NearbyPlaces.Nearest(new StringReader(Places), 40.9906, 29.0287);
        Expect.Equal(745044, near?.Id);
        Expect.Equal("Istanbul", near?.Name);
        // By Üsküdar's centre, though, it's Üsküdar.
        Expect.Equal("Üsküdar", NearbyPlaces.Nearest(new StringReader(Places), 41.025, 29.017)?.Name);
        Expect.Equal("Edinburgh", NearbyPlaces.Nearest(new StringReader(Places), 56.0, -3.2)?.Name);
    }

    [Test]
    public static void ATownBesideABigCityKeepsItsName()
    {
        // 1.5 km from Pantin's centre, 6 km from Paris's.
        Expect.Equal("Pantin", NearbyPlaces.Nearest(new StringReader(Paris), 48.9055, 2.4190)?.Name);
    }

    private const string Paris = "2988507\t48.85341\t2.3488\t2138551\tParis\n"
        + "3013131\t48.8601\t2.3507\t27332\tParis 04 Hôtel-de-Ville\n"
        + "2988621\t48.89437\t2.40935\t52922\tPantin\n"
        + "2980916\t48.93564\t2.35387\t96128\tSaint-Denis\n"
        + "9999999\t49.40\t2.30\t20000\tSaint\n";

    [Test]
    public static void ADistrictNamedAfterItsCityGivesTheCity()
    {
        var near = NearbyPlaces.Nearest(new StringReader(Paris), 48.8601, 2.3507);
        Expect.Equal(2988507, near?.Id);
        Expect.Equal("Paris", near?.Name);
        // Saint-Denis isn't a district of a "Saint" 50 km away.
        Expect.Equal("Saint-Denis", NearbyPlaces.Nearest(new StringReader(Paris), 48.936, 2.354)?.Name);
    }

    [Test]
    public static void NamesNoPlaceFartherThanTheLimit()
    {
        // The middle of the North Sea.
        Expect.Equal<NearbyPlace?>(null, NearbyPlaces.Nearest(new StringReader(Places), 56.5, 3.0));
        Expect.Equal<NearbyPlace?>(null, NearbyPlaces.Nearest(new StringReader(""), 41.0, 29.0));
    }

    [Test]
    public static void MeasuresAcrossTheDateLine()
    {
        Expect.Equal("Taveuni", NearbyPlaces.Nearest(new StringReader(Places), -16.8, -179.98)?.Name);
        Expect.Near(5.3, NearbyPlaces.DistanceKm(-16.8, 179.97, -16.8, -179.98), 0.2);
        Expect.Near(0, NearbyPlaces.DistanceKm(41, 29, 41, 29));
    }

    [Test]
    public static void AsksForAPlaceNameWithOnlyItsNumberAndTheLanguage()
    {
        var uri = OpenMeteo.PlaceUri(745044, "es-419");
        Expect.Equal(OpenMeteo.SearchHost, uri.Host);
        Expect.Equal("/v1/get", uri.AbsolutePath);
        Expect.Equal("?id=745044&language=es&format=json", uri.Query);
    }

    [Test]
    public static void ReadsThePlaceNameInTheAnswer()
    {
        // Recorded from geocoding-api.open-meteo.com/v1/get?id=745044&language=tr (2026-12-02).
        const string answer = """
            {"id":745044,"name":"İstanbul","latitude":41.01384,"longitude":28.94966,"elevation":39.0,"feature_code":"PPLA","country_code":"TR","admin1_id":745042,"timezone":"Europe/Istanbul","population":15701602,"postcodes":["34122"],"country_id":298795,"country":"Türkiye Cumhuriyeti","admin1":"İstanbul"}
            """;
        Expect.Equal("İstanbul", OpenMeteo.ParsePlaceName(answer));
        Expect.Equal<string?>(null, OpenMeteo.ParsePlaceName("""{"error":true,"reason":"Not found"}"""));
        Expect.Equal<string?>(null, OpenMeteo.ParsePlaceName("""{"name":"  "}"""));
        Expect.Throws<FormatException>(() => OpenMeteo.ParsePlaceName("<html>"));
    }
}
