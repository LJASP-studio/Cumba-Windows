using System.Runtime.InteropServices.WindowsRuntime;
using Cumba.Shell;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace Cumba.Widgets.Tray;

/// <summary>
/// Files' and folders' pictures as File Explorer draws them (the icon, or a photo's
/// thumbnail), and packaged apps' logos by app ID, read off the UI thread and kept for the
/// last few. UI thread only.
/// </summary>
internal static class FileIcons
{
    private const int Kept = 64;
    /// <summary>Pixels asked for: sharp at 36 points up to 2.5x scale.</summary>
    private const uint RequestedSize = 96;

    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> Order = [];
    private static readonly Dictionary<string, Task<ImageSource?>> Loading = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Cached(string path) => Cache.GetValueOrDefault(path);

    /// <summary>The path's picture; null when Windows has none for it (e.g. the file is gone).</summary>
    public static Task<ImageSource?> LoadAsync(string path)
    {
        if (Cache.TryGetValue(path, out var known))
        {
            return Task.FromResult<ImageSource?>(known);
        }
        if (!Loading.TryGetValue(path, out var task))
        {
            task = LoadNewAsync(path);
            Loading[path] = task;
        }
        return task;
    }

    private static async Task<ImageSource?> LoadNewAsync(string path)
    {
        try
        {
            var bytes = await Task.Run(() => ReadAsync(path));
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
            Store(path, bitmap);
            return bitmap;
        }
        catch (Exception e)
        {
            Log.Write($"file icon failed: {e.GetType().Name}");
            return null;
        }
        finally
        {
            Loading.Remove(path);
        }
    }

    /// <summary>The picture's encoded bytes, or null; off the UI thread.</summary>
    public static async Task<byte[]?> ReadAsync(string path)
    {
        try
        {
            if (path.StartsWith(Interop.ForegroundApp.AppIdPrefix, StringComparison.Ordinal))
            {
                return await AppLogoAsync(path[Interop.ForegroundApp.AppIdPrefix.Length..]);
            }
            StorageItemThumbnail? thumbnail = null;
            if (Directory.Exists(path))
            {
                var folder = await StorageFolder.GetFolderFromPathAsync(path);
                thumbnail = await folder.GetThumbnailAsync(ThumbnailMode.SingleItem, RequestedSize, ThumbnailOptions.ResizeThumbnail);
            }
            else if (File.Exists(path))
            {
                var file = await StorageFile.GetFileFromPathAsync(path);
                thumbnail = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, RequestedSize, ThumbnailOptions.ResizeThumbnail);
            }
            if (thumbnail is null)
            {
                return null;
            }
            using (thumbnail)
            {
                if (thumbnail.Size == 0 || thumbnail.Size > 8 * 1024 * 1024)
                {
                    return null;
                }
                var buffer = new Windows.Storage.Streams.Buffer((uint)thumbnail.Size);
                var read = await thumbnail.ReadAsync(buffer, (uint)thumbnail.Size, InputStreamOptions.None);
                return read.ToArray();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
            or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>A packaged app's logo, from its app ID (the clipboard history's source apps).</summary>
    private static async Task<byte[]?> AppLogoAsync(string appId)
    {
        var info = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(appId);
        var logo = info?.DisplayInfo.GetLogo(new Windows.Foundation.Size(RequestedSize, RequestedSize));
        if (logo is null)
        {
            return null;
        }
        using var stream = await logo.OpenReadAsync();
        if (stream.Size == 0 || stream.Size > 8 * 1024 * 1024)
        {
            return null;
        }
        var buffer = new Windows.Storage.Streams.Buffer((uint)stream.Size);
        var read = await stream.ReadAsync(buffer, (uint)stream.Size, InputStreamOptions.None);
        return read.ToArray();
    }

    private static void Store(string path, ImageSource image)
    {
        Cache[path] = image;
        Order.Remove(path);
        Order.AddFirst(path);
        while (Order.Count > Kept)
        {
            Cache.Remove(Order.Last!.Value);
            Order.RemoveLast();
        }
    }
}
