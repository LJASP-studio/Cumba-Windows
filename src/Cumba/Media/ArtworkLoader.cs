using Cumba.Core.Media;
using Cumba.Core.Themes;
using System.Runtime.InteropServices.WindowsRuntime;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Cumba.Media;

/// <summary>
/// The artwork Windows has for a track: read and averaged off the UI thread once per track,
/// decoded at the size the widget draws it, and kept in memory for the last few tracks.
/// Nothing is downloaded.
/// </summary>
internal sealed class ArtworkLoader(DispatcherQueue queue)
{
    private const int Kept = 4;

    /// <summary>The largest artwork drawn, the detailed media widget's, in device-independent pixels.</summary>
    private const int DecodeSize = 112;

    private sealed record Art(ImageSource? Image, HexColor? Glow);

    private readonly Dictionary<string, Art> cache = [];
    private readonly LinkedList<string> order = [];
    private readonly HashSet<string> loading = [];

    /// <summary>A track's artwork finished loading.</summary>
    public event Action? Loaded;

    public ImageSource? Image(string key, NowPlaying nowPlaying) => cache.GetValueOrDefault(Id(key, nowPlaying))?.Image;

    public HexColor? Glow(string key, NowPlaying nowPlaying) => cache.GetValueOrDefault(Id(key, nowPlaying))?.Glow;

    /// <summary>Starts loading a track's artwork unless it's there or on its way.</summary>
    public void Request(string key, NowPlaying nowPlaying, IRandomAccessStreamReference? thumbnail)
    {
        var id = Id(key, nowPlaying);
        if (thumbnail is null || loading.Contains(id) || cache.TryGetValue(id, out var known) && known.Image is not null)
        {
            return;
        }
        loading.Add(id);
        _ = LoadAsync(id, thumbnail);
    }

    private async Task LoadAsync(string id, IRandomAccessStreamReference thumbnail)
    {
        byte[]? bytes = null;
        HexColor? glow = null;
        try
        {
            (bytes, glow) = await Task.Run(() => ReadAsync(thumbnail));
        }
        catch (Exception e)
        {
            Log.Write($"artwork unreadable: {e.GetType().Name}");
        }
        queue.TryEnqueue(async () =>
        {
            ImageSource? image = null;
            if (bytes is not null)
            {
                try
                {
                    var bitmap = new BitmapImage { DecodePixelWidth = DecodeSize, DecodePixelType = DecodePixelType.Logical };
                    using var stream = new InMemoryRandomAccessStream();
                    await stream.WriteAsync(bytes.AsBuffer());
                    stream.Seek(0);
                    await bitmap.SetSourceAsync(stream);
                    image = bitmap;
                }
                catch (Exception e)
                {
                    Log.Write($"artwork undecodable: {e.GetType().Name}");
                }
            }
            loading.Remove(id);
            Store(id, new Art(image, glow));
            try
            {
                Loaded?.Invoke();
            }
            catch (Exception e)
            {
                // On the dispatcher an exception would end the app without a word.
                Log.Write($"artwork update failed: {e}");
            }
        });
    }

    private static async Task<(byte[]?, HexColor?)> ReadAsync(IRandomAccessStreamReference thumbnail)
    {
        using var stream = await thumbnail.OpenReadAsync();
        if (stream.Size == 0 || stream.Size > 16 * 1024 * 1024)
        {
            return (null, null);
        }
        var buffer = new Windows.Storage.Streams.Buffer((uint)stream.Size);
        await stream.ReadAsync(buffer, (uint)stream.Size, InputStreamOptions.None);
        var bytes = buffer.ToArray();
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            new BitmapTransform { ScaledWidth = 8, ScaledHeight = 8, InterpolationMode = BitmapInterpolationMode.Fant },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return (bytes, ArtworkColor.Average(pixels.DetachPixelData()));
    }

    private void Store(string id, Art art)
    {
        cache[id] = art;
        order.Remove(id);
        order.AddFirst(id);
        while (order.Count > Kept)
        {
            cache.Remove(order.Last!.Value);
            order.RemoveLast();
        }
    }

    private static string Id(string key, NowPlaying n) => $"{key}\n{n.Title}\n{n.Artist}\n{n.Album}";
}
