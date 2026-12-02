using System.Globalization;

namespace Cumba.Core.Weather;

/// <summary>A populated place from the bundled list: its GeoNames number, where it is and its name.</summary>
public readonly record struct NearbyPlace(int Id, double Latitude, double Longitude, string Name);

/// <summary>
/// The populated place nearest to a location, for "Use My Location". The list ships with the
/// app (GeoNames' places of more than 15,000 people, CC BY 4.0), so the location never leaves
/// the PC for its name; the Mac asks Apple Maps instead. One place per line:
/// "id\tlatitude\tlongitude\tname", made by tools/make-places.py.
/// </summary>
public static class NearbyPlaces
{
    /// <summary>Farther than this from every place (at sea, in empty land) the widget keeps "My Location".</summary>
    public const double MaxDistanceKm = 50;

    private const double EarthRadiusKm = 6371.0088;

    /// <summary>The nearest place within <see cref="MaxDistanceKm"/>; null when none is that close.</summary>
    public static NearbyPlace? Nearest(TextReader list, double latitude, double longitude)
    {
        NearbyPlace? best = null;
        var bestDistance = MaxDistanceKm;
        // A degree of latitude is about 111 km everywhere, so most lines are skipped on that alone.
        var latitudeWindow = MaxDistanceKm / 111.0 + 0.01;
        while (list.ReadLine() is { } line)
        {
            var span = line.AsSpan();
            if (!Field(ref span, out var idText) || !Field(ref span, out var latitudeText) || !Field(ref span, out var longitudeText)
                || span.IsEmpty
                || !double.TryParse(latitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var placeLatitude)
                || Math.Abs(placeLatitude - latitude) > latitudeWindow
                || !double.TryParse(longitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var placeLongitude)
                || !int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }
            var distance = DistanceKm(latitude, longitude, placeLatitude, placeLongitude);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = new NearbyPlace(id, placeLatitude, placeLongitude, span.Trim().ToString());
            }
        }
        return best is { Name.Length: > 0 } ? best : null;
    }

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
