using System.Runtime.InteropServices.WindowsRuntime;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Cumba.Widgets.ClipHistory;

/// <summary>
/// The icons of the apps copies came from, for the cards' bands. Windows hands an app's
/// icon or logo over centered on a wide transparent square, so the margin is cut away to
/// show it at the band's 14 points, as the Mac's app icon fills its frame. UI thread only.
/// </summary>
internal static class AppIcons
{
    private const int Kept = 32;

    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Task<ImageSource?>> Loading = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Cached(string key) => Cache.GetValueOrDefault(key);

    /// <param name="key">A program's path, or a packaged app's "aumid:" key.</param>
    public static Task<ImageSource?> LoadAsync(string key)
    {
        if (Cache.TryGetValue(key, out var known))
        {
            return Task.FromResult<ImageSource?>(known);
        }
        if (!Loading.TryGetValue(key, out var task))
        {
            task = LoadNewAsync(key);
            Loading[key] = task;
        }
        return task;
    }

    private static async Task<ImageSource?> LoadNewAsync(string key)
    {
        try
        {
            var bytes = await Task.Run(async () => await FileIcons.ReadAsync(key) is { } raw ? await TrimAsync(raw) : null);
            if (bytes is null)
            {
                return null;
            }
            var bitmap = new BitmapImage();
            using (var stream = new InMemoryRandomAccessStream())
            {
                await stream.WriteAsync(bytes.AsBuffer());
                stream.Seek(0);
                await bitmap.SetSourceAsync(stream);
            }
            if (Cache.Count >= Kept)
            {
                Cache.Clear();
            }
            Cache[key] = bitmap;
            return bitmap;
        }
        catch (Exception e)
        {
            Log.Write($"app icon failed: {e.GetType().Name}");
            return null;
        }
        finally
        {
            Loading.Remove(key);
        }
    }

    /// <summary>The picture cut to the square around what's drawn in it.</summary>
    private static async Task<byte[]> TrimAsync(byte[] encoded)
    {
        using var input = new InMemoryRandomAccessStream();
        await input.WriteAsync(encoded.AsBuffer());
        input.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(input);
        var (width, height) = ((int)decoder.PixelWidth, (int)decoder.PixelHeight);
        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var pixels = data.DetachPixelData();
        int left = width, top = height, right = -1, bottom = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] > 8)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }
        if (right < 0)
        {
            return encoded;
        }
        // A square around the drawing, centered, so a wide icon isn't stretched.
        var side = Math.Max(right - left, bottom - top) + 1;
        var x0 = Math.Clamp((left + right + 1 - side) / 2, 0, Math.Max(0, width - side));
        var y0 = Math.Clamp((top + bottom + 1 - side) / 2, 0, Math.Max(0, height - side));
        side = Math.Min(side, Math.Min(width - x0, height - y0));
        var cropped = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            Array.Copy(pixels, ((y0 + y) * width + x0) * 4, cropped, y * side * 4, side * 4);
        }
        using var output = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)side, (uint)side, 96, 96, cropped);
        await encoder.FlushAsync();
        output.Seek(0);
        var buffer = new Windows.Storage.Streams.Buffer((uint)output.Size);
        var read = await output.ReadAsync(buffer, (uint)output.Size, InputStreamOptions.None);
        return read.ToArray();
    }
}
