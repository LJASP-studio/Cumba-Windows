using System.Runtime.InteropServices.WindowsRuntime;
using Cumba.Core.Clipboard;
using Cumba.Shell;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Cumba.Widgets.ClipHistory;

internal sealed partial class ClipboardService
{
    /// <summary>A small picture of an image or screenshot, decoded off the UI thread at the size cards draw it.</summary>
    private async Task MakeThumbnailAsync(ClipItem item, byte[]? bytes, (int Width, int Height)? size)
    {
        try
        {
            if (bytes is null && item.Content.Kind == ClipKind.Screenshot)
            {
                var file = await Task.Run(() => ClipboardReader.ReadImageFileAsync(item.Content.Paths[0]));
                if (file is null)
                {
                    return;
                }
                (bytes, size) = (file.Value.Bytes, file.Value.Size);
            }
            if (bytes is null || history.Find(item.Id) is null)
            {
                return;
            }
            var bitmap = new BitmapImage { DecodePixelType = DecodePixelType.Logical };
            if (size is { } s && Math.Min(s.Width, s.Height) > ThumbnailSide)
            {
                // The shorter side at the card's size, so filling the card stays sharp.
                if (s.Width < s.Height)
                {
                    bitmap.DecodePixelWidth = ThumbnailSide;
                }
                else
                {
                    bitmap.DecodePixelHeight = ThumbnailSide;
                }
            }
            using (var stream = new InMemoryRandomAccessStream())
            {
                await stream.WriteAsync(bytes.AsBuffer());
                stream.Seek(0);
                await bitmap.SetSourceAsync(stream);
            }
            if (history.Find(item.Id) is null)
            {
                return;
            }
            thumbnails[item.Id] = bitmap;
            if (size is { } known)
            {
                history.SetPixelSize(item.Id, known.Width, known.Height);
            }
            Publish();
        }
        catch (Exception e)
        {
            Log.Write($"clipboard thumbnail failed: {e.GetType().Name}");
        }
    }
}
