using System.Runtime.InteropServices.WindowsRuntime;
using Cumba.Core.Clipboard;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Cumba.Widgets.ClipHistory;

/// <summary>What was read from the clipboard, with an image's full size.</summary>
internal sealed record ClipRead(ClipContent Content, (int Width, int Height)? Size);

/// <summary>
/// Reads and writes the clipboard's content for the history. Files come first (File
/// Explorer puts nothing else worth keeping), then text, then an image; images are turned
/// into PNG off the UI thread.
/// </summary>
internal static class ClipboardReader
{
    /// <summary>Bigger bitmaps on the clipboard aren't read at all.</summary>
    private const ulong MaxSourceBytes = 256UL * 1024 * 1024;
    private const long MaxPixels = 50_000_000;
    private const long MaxScreenshotBytes = 64L * 1024 * 1024;

    /// <summary>The content worth keeping, or null. Call it on the UI thread; the image work runs off it.</summary>
    public static async Task<ClipRead?> ReadAsync(DataPackageView view)
    {
        if (view.Contains(StandardDataFormats.StorageItems))
        {
            var items = await view.GetStorageItemsAsync();
            if (ClipContent.FromFiles(items.Select(i => i.Path)) is { } files)
            {
                return new ClipRead(files, null);
            }
        }
        if (view.Contains(StandardDataFormats.Text))
        {
            var text = await view.GetTextAsync();
            if (ClipContent.FromText(text) is { } content)
            {
                return new ClipRead(content, null);
            }
        }
        // The app's own PNG keeps transparency that the bitmap form loses, as the Mac keeps an
        // image in its own type.
        if (view.Contains(PngFormat) && await view.GetDataAsync(PngFormat) is IRandomAccessStream png
            && await Task.Run(() => ReadPngAsync(png)) is { } fromPng)
        {
            return fromPng;
        }
        if (view.Contains(StandardDataFormats.Bitmap))
        {
            var bitmap = await view.GetBitmapAsync();
            return await Task.Run(() => ReadImageAsync(bitmap));
        }
        return null;
    }

    /// <summary>The clipboard format browsers, Office and image editors put PNG images in.</summary>
    private const string PngFormat = "PNG";

    /// <summary>A PNG from the clipboard as it is, once its size checks out; null to fall back to the bitmap.</summary>
    private static async Task<ClipRead?> ReadPngAsync(IRandomAccessStream stream)
    {
        try
        {
            using (stream)
            {
                if (stream.Size == 0 || stream.Size > ClipContent.MaxImageBytes)
                {
                    return null;
                }
                var bytes = await ReadAllAsync(stream);
                var size = await PixelSizeAsync(bytes);
                if (size.Width == 0 || size.Height == 0 || (long)size.Width * size.Height > MaxPixels)
                {
                    return null;
                }
                return ClipContent.FromImage(bytes) is { } content ? new ClipRead(content, size) : null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The clipboard's bitmap as PNG (Windows hands it over as BMP, many times larger).</summary>
    private static async Task<ClipRead?> ReadImageAsync(RandomAccessStreamReference bitmap)
    {
        using var stream = await bitmap.OpenReadAsync();
        if (stream.Size == 0 || stream.Size > MaxSourceBytes)
        {
            return null;
        }
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var width = decoder.OrientedPixelWidth;
        var height = decoder.OrientedPixelHeight;
        if (width == 0 || height == 0 || (long)width * height > MaxPixels)
        {
            return null;
        }
        var alpha = decoder.BitmapAlphaMode;
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, alpha, new BitmapTransform(),
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        using var output = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, alpha, width, height, decoder.DpiX, decoder.DpiY, pixels.DetachPixelData());
        await encoder.FlushAsync();
        if (output.Size == 0 || output.Size > ClipContent.MaxImageBytes)
        {
            return null;
        }
        var png = await ReadAllAsync(output);
        return ClipContent.FromImage(png) is { } content ? new ClipRead(content, ((int)width, (int)height)) : null;
    }

    /// <summary>A screenshot file's bytes and full size; null when it's gone or unreadable. Reads the file.</summary>
    public static async Task<(byte[] Bytes, (int Width, int Height) Size)?> ReadImageFileAsync(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > MaxScreenshotBytes)
            {
                return null;
            }
            var bytes = await File.ReadAllBytesAsync(path);
            return (bytes, await PixelSizeAsync(bytes));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>An image's full size, read from its header.</summary>
    public static async Task<(int Width, int Height)> PixelSizeAsync(byte[] bytes)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        return ((int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
    }

    /// <summary>
    /// What goes back on the clipboard for an item: a screenshot as its file and its image,
    /// so it pastes into chats and editors alike. Null when its files are gone. Reads files,
    /// so call it off the UI thread.
    /// </summary>
    public static async Task<Func<DataPackage>?> PrepareAsync(ClipContent content)
    {
        switch (content.Kind)
        {
            case ClipKind.Text:
            {
                var text = content.Text ?? "";
                return () => Package(p => p.SetText(text));
            }
            case ClipKind.Link:
            {
                // As a link too, as the Mac writes it as a URL as well as text.
                var text = content.Text ?? "";
                var link = Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri : null;
                return () => Package(p =>
                {
                    p.SetText(text);
                    if (link is not null)
                    {
                        p.SetWebLink(link);
                    }
                });
            }
            case ClipKind.Image:
            {
                // As PNG and as a bitmap, so apps that read either get it, transparency included.
                var png = content.ImageData ?? [];
                return () => Package(p =>
                {
                    p.SetData(PngFormat, ReadOnlyStream(png));
                    p.SetBitmap(RandomAccessStreamReference.CreateFromStream(ReadOnlyStream(png)));
                });
            }
            case ClipKind.Files:
            {
                var items = await Tray.FileShell.StorageItemsAsync(content.Paths);
                return items.Count == 0 ? null : () => Package(p => p.SetStorageItems(items, readOnly: true));
            }
            case ClipKind.Screenshot:
            {
                var items = await Tray.FileShell.StorageItemsAsync(content.Paths);
                var file = await ReadImageFileAsync(content.Paths[0]);
                if (items.Count == 0 || file is null)
                {
                    return null;
                }
                var png = file.Value.Bytes;
                return () => Package(p =>
                {
                    p.SetStorageItems(items, readOnly: true);
                    p.SetBitmap(RandomAccessStreamReference.CreateFromStream(ReadOnlyStream(png)));
                });
            }
            default:
                return null;
        }
    }

    private static DataPackage Package(Action<DataPackage> fill)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        fill(package);
        return package;
    }

    /// <summary>The bytes as a stream the package reads when it's put on the clipboard.</summary>
    private static IRandomAccessStream ReadOnlyStream(byte[] bytes) => new MemoryStream(bytes, writable: false).AsRandomAccessStream();

    private static async Task<byte[]> ReadAllAsync(IRandomAccessStream stream)
    {
        stream.Seek(0);
        var buffer = new Windows.Storage.Streams.Buffer((uint)stream.Size);
        var read = await stream.ReadAsync(buffer, (uint)stream.Size, InputStreamOptions.None);
        return read.ToArray();
    }
}
