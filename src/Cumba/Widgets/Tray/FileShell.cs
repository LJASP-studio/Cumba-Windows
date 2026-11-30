using System.ComponentModel;
using System.Diagnostics;
using Cumba.Interop;
using Cumba.Shell;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Cumba.Widgets.Tray;

/// <summary>
/// What the tray and the clipboard history do with a file: open it with its app, show it in
/// File Explorer, or share it with Windows' Share window (the Mac's AirDrop). All of it
/// through the shell's documented calls, never a command line.
/// </summary>
internal static class FileShell
{
    /// <summary>One Share window helper per window it opens over.</summary>
    private static readonly Dictionary<IntPtr, DataTransferManager> Managers = [];
    private static IReadOnlyList<IStorageItem> pending = [];
    private static string pendingTitle = "";

    /// <summary>Opens a file or folder as a double-click in File Explorer would.</summary>
    public static void Open(string path) => _ = Task.Run(() =>
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Log.Write($"open failed: {e.GetType().Name}");
        }
    });

    /// <summary>Shows the item in its folder in File Explorer, selected.</summary>
    public static void Reveal(string path)
    {
        // The shell call needs a single-threaded apartment and may touch the disk: its own thread.
        var thread = new Thread(() =>
        {
            try
            {
                if (!TrayNative.Reveal(path))
                {
                    Log.Write($"reveal failed");
                }
            }
            catch (Exception e)
            {
                Log.Write($"reveal failed: {e.GetType().Name}");
            }
        })
        { IsBackground = true, Name = "Cumba reveal" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>
    /// Windows' Share window for these files, over the given window; folders are left out, as
    /// share targets take files. Call it on the UI thread.
    /// </summary>
    public static async Task ShareAsync(IntPtr window, IReadOnlyList<string> paths, string title)
    {
        try
        {
            var files = await Task.Run(() => FilesAsync(paths));
            if (files.Count == 0 || window == IntPtr.Zero)
            {
                return;
            }
            pending = files;
            pendingTitle = files.Count == 1 ? files[0].Name : title;
            var interop = DataTransferManager.As<TrayNative.IDataTransferManagerInterop>();
            if (!Managers.ContainsKey(window))
            {
                var id = TrayNative.DataTransferManagerId;
                var manager = WinRT.MarshalInterface<DataTransferManager>.FromAbi(interop.GetForWindow(window, ref id));
                manager.DataRequested += OnDataRequested;
                Managers[window] = manager;
            }
            interop.ShowShareUIForWindow(window);
        }
        catch (Exception e)
        {
            Log.Write($"share failed: {e.GetType().Name} {e.HResult:X8}");
        }
    }

    private static void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
    {
        var data = args.Request.Data;
        // The Share window needs a title.
        data.Properties.Title = pendingTitle;
        data.RequestedOperation = DataPackageOperation.Copy;
        data.SetStorageItems(pending, readOnly: true);
    }

    private static async Task<List<IStorageItem>> FilesAsync(IEnumerable<string> paths) =>
        (await StorageItemsAsync(paths)).Where(i => i is StorageFile).ToList();

    /// <summary>The files and folders that are still there, in order. Reads the disk, so call it off the UI thread.</summary>
    public static async Task<List<IStorageItem>> StorageItemsAsync(IEnumerable<string> paths)
    {
        var items = new List<IStorageItem>();
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    items.Add(await StorageFile.GetFileFromPathAsync(path));
                }
                else if (Directory.Exists(path))
                {
                    items.Add(await StorageFolder.GetFolderFromPathAsync(path));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                or System.Runtime.InteropServices.COMException)
            {
                // Gone or out of reach: left out.
            }
        }
        return items;
    }
}
