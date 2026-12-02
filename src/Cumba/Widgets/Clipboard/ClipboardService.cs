using System.Runtime.InteropServices;
using Cumba.Core.Clipboard;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using WinClipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace Cumba.Widgets.ClipHistory;

/// <summary>
/// The clipboard history, app-wide and on the UI thread, while a Clipboard History widget is
/// in the layout. Windows tells a message-only window when the clipboard changes
/// (AddClipboardFormatListener), so nothing polls. Items apps mark as private are skipped,
/// what Cumba puts back itself isn't recorded again, and nothing is written to disk; the
/// history is emptied when the widget leaves the layout.
/// </summary>
internal sealed partial class ClipboardService
{
    public const string Kind = "clipboard";
    public const string ScreenshotsKey = "clipboard.includesScreenshots";

    /// <summary>Thumbnails are decoded this tall (or wide), in view pixels: enough to fill a card.</summary>
    private const int ThumbnailSide = 160;
    private const string WindowClass = "Cumba.Clipboard";

    private static readonly Native.WndProc Procedure = WindowProc;

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly ClipboardHistory history = new();
    private readonly Dictionary<Guid, ImageSource> thumbnails = [];
    private readonly ScreenshotWatcher screenshots = new();
    private IntPtr hwnd;
    private bool listening;
    private bool watchingScreenshots;
    private uint lastSequence;
    /// <summary>The clipboard's number right after Cumba wrote to it; that change isn't recorded.</summary>
    private uint ownSequence;
    private int readGeneration;

    public ClipboardService(DispatcherQueue queue, AppModel model)
    {
        this.queue = queue;
        this.model = model;
        screenshots.Found += path => queue.Post("screenshot", () => OnScreenshot(path));
        Current = this;
    }

    /// <summary>The one instance, for the widget's settings section.</summary>
    public static ClipboardService? Current { get; private set; }

    /// <summary>Items were added, removed or copied, or a thumbnail is ready.</summary>
    public event Action? Changed;

    public IReadOnlyList<ClipItem> Items => history.Items;

    public Guid? LastCopiedId => history.LastCopiedId;

    /// <summary>The Screenshots folder couldn't be watched.</summary>
    public bool ScreenshotsUnavailable { get; private set; }

    /// <summary>The Screenshots folder's name as File Explorer shows it, once known.</summary>
    public string? ScreenshotsFolderName => screenshots.FolderName;

    /// <summary>Done when the screenshot setting has been applied, for Settings to show the outcome.</summary>
    public Task ScreenshotsApplied { get; private set; } = Task.CompletedTask;

    public void Start()
    {
        model.Changed += what =>
        {
            if ((what & (ModelChange.Tabs | ModelChange.Widgets)) != 0)
            {
                Sync();
            }
        };
        Sync();
    }

    public ImageSource? Thumbnail(Guid id) => thumbnails.GetValueOrDefault(id);

    /// <summary>Puts an item back on the clipboard; it moves to the top and shows as copied.</summary>
    public void Copy(Guid id) => _ = CopyAsync(id);

    public void Remove(Guid id)
    {
        if (history.Remove(id))
        {
            Publish();
        }
    }

    public void Clear()
    {
        history.Clear();
        Publish();
    }

    /// <summary>Listens only while the widget is in the layout, and watches screenshots only when asked.</summary>
    private void Sync()
    {
        var active = model.Layout.Contains(Kind);
        if (active && !listening)
        {
            listening = StartListening();
        }
        else if (!active && listening)
        {
            ClipboardNative.RemoveClipboardFormatListener(hwnd);
            listening = false;
            history.Clear();
            Publish();
            Log.Write($"clipboard history stopped");
        }
        var wantsScreenshots = active && model.Settings.GetFlag(ScreenshotsKey, false);
        if (wantsScreenshots && !watchingScreenshots)
        {
            watchingScreenshots = true;
            ScreenshotsApplied = StartScreenshotsAsync();
        }
        else if (!wantsScreenshots && watchingScreenshots)
        {
            watchingScreenshots = false;
            ScreenshotsUnavailable = false;
            screenshots.Stop();
        }
    }

    private bool StartListening()
    {
        if (hwnd == IntPtr.Zero)
        {
            hwnd = CreateWindow();
        }
        if (hwnd == IntPtr.Zero || !ClipboardNative.AddClipboardFormatListener(hwnd))
        {
            Log.Write($"clipboard listener failed: {Marshal.GetLastWin32Error()}");
            return false;
        }
        // What's on the clipboard already isn't recorded, as on the Mac.
        lastSequence = ClipboardNative.GetClipboardSequenceNumber();
        Log.Write($"clipboard history started");
        return true;
    }

    private async Task StartScreenshotsAsync()
    {
        var ok = await Task.Run(() => screenshots.Start());
        if (!watchingScreenshots)
        {
            screenshots.Stop();
            return;
        }
        ScreenshotsUnavailable = !ok;
        Publish();
    }

    private void OnClipboardUpdate()
    {
        var sequence = ClipboardNative.GetClipboardSequenceNumber();
        if (!listening || sequence == ownSequence || sequence == lastSequence)
        {
            return;
        }
        lastSequence = sequence;
        if (ClipboardNative.IsMarkedPrivate(hwnd))
        {
            Log.Write($"clipboard item skipped: marked private");
            return;
        }
        // The app in front made the copy, as the Mac takes the frontmost app.
        _ = ReadAsync(++readGeneration, Interop.ForegroundApp.Current());
    }

    private async Task ReadAsync(int generation, string? app)
    {
        try
        {
            var read = await ClipboardReader.ReadAsync(await ContentAsync());
            // Something newer came meanwhile, or the widget left: that one counts.
            if (read is null || generation != readGeneration || !listening)
            {
                return;
            }
            var item = history.Record(read.Content, DateTimeOffset.Now);
            if (read.Size is { } size)
            {
                history.SetPixelSize(item.Id, size.Width, size.Height);
            }
            item.App = app;
            Log.Write($"clipboard recorded {read.Content.Kind}");
            Publish();
            if (app is not null && AppIcons.Cached(app) is null && await AppIcons.LoadAsync(app) is not null)
            {
                // The cards drew the kind's symbol meanwhile; now they can show the app.
                Publish();
            }
            if (read.Content.Kind == ClipKind.Image)
            {
                await MakeThumbnailAsync(item, read.Content.ImageData, read.Size);
            }
        }
        catch (Exception e)
        {
            // Never the content itself in the log.
            Log.Write($"clipboard unreadable: {e.GetType().Name} {e.HResult:X8}");
        }
    }

    /// <summary>The clipboard's content; another app may hold the clipboard for a moment, so a short retry.</summary>
    private static async Task<Windows.ApplicationModel.DataTransfer.DataPackageView> ContentAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return WinClipboard.GetContent();
            }
            catch (Exception) when (attempt < 3)
            {
                await Task.Delay(60);
            }
        }
    }

    private void OnScreenshot(string path)
    {
        if (!watchingScreenshots || !listening)
        {
            return;
        }
        var item = history.RecordScreenshot(path, DateTimeOffset.Now);
        Log.Write($"clipboard recorded screenshot");
        Publish();
        _ = MakeThumbnailAsync(item, null, null);
    }

    private async Task CopyAsync(Guid id)
    {
        if (history.Find(id) is not { } item)
        {
            return;
        }
        try
        {
            var make = await Task.Run(() => ClipboardReader.PrepareAsync(item.Content));
            if (make is null)
            {
                // Its file is gone.
                Remove(id);
                return;
            }
            WinClipboard.SetContent(make());
            // Rendered now, so it stays after Cumba quits and the change below is final.
            WinClipboard.Flush();
            ownSequence = ClipboardNative.GetClipboardSequenceNumber();
            lastSequence = ownSequence;
            history.MarkCopied(id);
            Publish();
        }
        catch (Exception e)
        {
            Log.Write($"clipboard copy failed: {e.GetType().Name} {e.HResult:X8}");
        }
    }

    /// <summary>Lets go of thumbnails of items that are gone, then tells the widgets.</summary>
    private void Publish()
    {
        foreach (var gone in thumbnails.Keys.Where(id => history.Find(id) is null).ToList())
        {
            thumbnails.Remove(gone);
        }
        try
        {
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Log.Write($"clipboard widget update failed: {e}");
        }
    }
}
