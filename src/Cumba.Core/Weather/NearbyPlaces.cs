using System.Globalization;

namespace Cumba.Core.Weather;

/// <summary>A populated place from the bundled list: its GeoNames number, where it is, how many live there and its name.</summary>
public readonly record struct NearbyPlace(int Id, double Latitude, double Longitude, int Population, string Name);

/// <summary>
/// The populated place you're in, for "Use My Location". The list ships with the app
/// (GeoNames' places of more than 15,000 people, CC BY 4.0), so the location never leaves the
/// PC for its name; the Mac asks Apple Maps instead. One place per line:
/// "id\tlatitude\tlongitude\tpopulation\tname", made by tools/make-places.py.
/// </summary>
public static class NearbyPlaces
{
    /// <summary>Farther than this from every place (at sea, in empty land) the widget keeps "My Location".</summary>
    public const double MaxDistanceKm = 50;

    /// <summary>How near a city must be to stand for one of its districts named after it.</summary>
    public const double CityOfDistrictKm = 30;

    /// <summary>Closer than this to a place's point counts as its centre.</summary>
    private const double CentreKm = 0.5;

    /// <summary>Below this a place counts as this big, so a missing population doesn't hide it.</summary>
    private const int SmallestPopulation = 1000;

    private const double EarthRadiusKm = 6371.0088;

    /// <summary>
    /// The place you're most likely in, within <see cref="MaxDistanceKm"/>; null when none is
    /// that close. A place reaches farther the bigger it is, so the distance is measured in
    /// the place's own size (the cube root of its population): inside Istanbul, away from any
    /// district's centre, that's Istanbul; near a town's centre, that's the town. GeoNames
    /// also lists some cities' districts as places named after the city ("Paris 04
    /// Hôtel-de-Ville"); for one of those the city itself is named, as Apple Maps does.
    /// </summary>
    public static NearbyPlace? Nearest(TextReader list, double latitude, double longitude)
    {
        var places = new List<(NearbyPlace Place, double Distance)>();
        // A degree of latitude is about 111 km everywhere, so most lines are skipped on that alone.
        var latitudeWindow = MaxDistanceKm / 111.0 + 0.01;
        while (list.ReadLine() is { } line)
        {
            var span = line.AsSpan();
            if (!Field(ref span, out var idText) || !Field(ref span, out var latitudeText) || !Field(ref span, out var longitudeText)
                || !Field(ref span, out var populationText) || span.Trim().IsEmpty
                || !double.TryParse(latitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var placeLatitude)
                || Math.Abs(placeLatitude - latitude) > latitudeWindow
                || !double.TryParse(longitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var placeLongitude)
                || !int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || !int.TryParse(populationText, NumberStyles.None, CultureInfo.InvariantCulture, out var population))
            {
                continue;
            }
            var distance = DistanceKm(latitude, longitude, placeLatitude, placeLongitude);
            if (distance <= MaxDistanceKm)
            {
                places.Add((new NearbyPlace(id, placeLatitude, placeLongitude, population, span.Trim().ToString()), distance));
            }
        }
        if (places.Count == 0)
        {
            return null;
        }
        var found = places.MinBy(p => Math.Max(p.Distance, CentreKm) / Math.Cbrt(Math.Max(p.Place.Population, SmallestPopulation))).Place;
        var city = places
            .Where(p => p.Distance <= CityOfDistrictKm && IsDistrictOf(found.Name, p.Place.Name))
            .OrderByDescending(p => p.Place.Name.Length)
            .Select(p => (NearbyPlace?)p.Place)
            .FirstOrDefault();
        return city ?? found;
    }

    /// <summary>"Paris 04 Hôtel-de-Ville" or "Hamburg-Altona" of "Paris" or "Hamburg".</summary>
    private static bool IsDistrictOf(string district, string city) =>
        city.Length >= 3 && district.Length > city.Length + 1
        && district.StartsWith(city, StringComparison.Ordinal) && district[city.Length] is ' ' or '-';

    /// <summary>Great-circle distance in kilometres (haversine), right across the 180th meridian too.</summary>
    public static double DistanceKm(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        static double Radians(double degrees) => degrees * Math.PI / 180;
        var dLatitude = Radians(latitude2 - latitude1);
        var dLongitude = Radians(longitude2 - longitude1);
        var a = Math.Pow(Math.Sin(dLatitude / 2), 2)
            + Math.Cos(Radians(latitude1)) * Math.Cos(Radians(latitude2)) * Math.Pow(Math.Sin(dLongitude / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Takes the text up to the next tab off the front of <paramref name="rest"/>.</summary>
    private static bool Field(ref ReadOnlySpan<char> rest, out ReadOnlySpan<char> field)
    {
        var tab = rest.IndexOf('\t');
        if (tab < 0)
        {
            field = default;
            return false;
        }
        field = rest[..tab];
        rest = rest[(tab + 1)..];
        return true;
    }
}
