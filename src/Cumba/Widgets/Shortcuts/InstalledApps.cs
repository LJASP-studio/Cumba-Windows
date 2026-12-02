using System.Globalization;
using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets.Shortcuts;

/// <summary>
/// The apps in the Start menu's list (the system's Apps folder), for picking Shortcuts
/// favorites: each one's name and its ID there. Read on a thread of its own, as the shell
/// wants, and kept for a minute so that the settings page can rebuild without reading again.
/// </summary>
internal static class InstalledApps
{
    internal sealed record App(string Id, string Name);

    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);
    private static (DateTime At, Task<IReadOnlyList<App>> List)? cache;

    /// <summary>The list when it was read less than a minute ago; null otherwise.</summary>
    public static IReadOnlyList<App>? Cached =>
        cache is { } c && DateTime.UtcNow - c.At < Fresh && c.List.IsCompletedSuccessfully ? c.List.Result : null;

    /// <summary>The apps by name; empty when the list can't be read.</summary>
    public static Task<IReadOnlyList<App>> ListAsync(CultureInfo culture)
    {
        if (cache is { } c && DateTime.UtcNow - c.At < Fresh)
        {
            return c.List;
        }
        var done = new TaskCompletionSource<IReadOnlyList<App>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => done.SetResult(Read(culture))) { IsBackground = true, Name = "Cumba apps" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        cache = (DateTime.UtcNow, done.Task);
        return done.Task;
    }

    private static IReadOnlyList<App> Read(CultureInfo culture)
    {
        var apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        ShortcutsNative.IEnumShellItems? items = null;
        try
        {
            var folderId = ShortcutsNative.AppsFolderId;
            var itemId = ShortcutsNative.ShellItemId;
            ShortcutsNative.SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref itemId, out var folder);
            var handler = ShortcutsNative.EnumItemsHandler;
            var listId = ShortcutsNative.EnumShellItemsId;
            IntPtr pointer;
            try
            {
                folder.BindToHandler(IntPtr.Zero, ref handler, ref listId, out pointer);
            }
            finally
            {
                Marshal.ReleaseComObject(folder);
            }
            try
            {
                items = (ShortcutsNative.IEnumShellItems)Marshal.GetObjectForIUnknown(pointer);
            }
            finally
            {
                Marshal.Release(pointer);
            }
            while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
            {
                var id = Name(item, ShortcutsNative.SIGDN_PARSINGNAME);
                var name = Name(item, ShortcutsNative.SIGDN_NORMALDISPLAY);
                Marshal.ReleaseComObject(item);
                if (id is { Length: > 0 } && name is { Length: > 0 })
                {
                    apps.TryAdd(id, new App(id, name));
                }
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException)
        {
            Log.Write($"apps unreadable: {e.HResult:X8}");
        }
        finally
        {
            if (items is not null)
            {
                Marshal.ReleaseComObject(items);
            }
        }
        var order = StringComparer.Create(culture, ignoreCase: true);
        return apps.Values.OrderBy(a => a.Name, order).ToList();
    }

    private static string? Name(ShortcutsNative.IShellItem item, uint form)
    {
        try
        {
            item.GetDisplayName(form, out var pointer);
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }
        catch (COMException)
        {
            return null;
        }
    }
}
