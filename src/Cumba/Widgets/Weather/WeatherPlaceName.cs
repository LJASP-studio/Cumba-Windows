using System.IO.Compression;
using System.Text;
using Cumba.Core.Weather;
using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>
/// The name "Use My Location" shows, as the Mac finds it with Apple Maps: the nearest place in
/// the bundled GeoNames list, found on this PC, then its name in the app's language from
/// Open-Meteo. Only the place's number and the language go out, never the location. Asked
/// only when the rounded location moved; null (so "My Location") when no place is near.
/// </summary>
internal static class WeatherPlaceName
{
    private static (int Id, string Language, string Name)? last;

    private static string ListPath => Path.Combine(AppContext.BaseDirectory, "Assets", "Places.tsv.gz");

    /// <summary>On the UI thread; the list is read and the name fetched off it.</summary>
    public static async Task<string?> FindAsync(double latitude, double longitude, string language)
    {
        if (await Task.Run(() => Nearest(latitude, longitude)) is not { } place)
        {
            return null;
        }
        if (last is { } known && known.Id == place.Id && known.Language == language)
        {
            return known.Name;
        }
        try
        {
            var uri = OpenMeteo.PlaceUri(place.Id, language);
            var name = await Task.Run(async () => OpenMeteo.ParsePlaceName(await FeedHttp.GetStringAsync(uri, 64 * 1024))) ?? place.Name;
            last = (place.Id, language, name);
            return name;
        }
        catch (Exception e)
        {
            // The list's own name (often the local or English one) is better than none.
            Log.Write($"weather place name failed: {FeedHttp.Describe(e)}");
            return place.Name;
        }
    }

    private static NearbyPlace? Nearest(double latitude, double longitude)
    {
        try
        {
            using var file = File.OpenRead(ListPath);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            return NearbyPlaces.Nearest(reader, latitude, longitude);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write($"weather place list unreadable: {e.GetType().Name}");
            return null;
        }
    }
}
