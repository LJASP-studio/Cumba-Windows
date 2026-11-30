using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets.Shortcuts;

/// <summary>
/// Picks a Shortcuts favorite with the system's Open dialog: an app or file (a Start menu
/// shortcut stays a shortcut) or a folder. Modal on the UI thread, like the theme import.
/// </summary>
internal static class ShortcutPicker
{
    /// <summary>The picked path, or null when cancelled or the pick isn't a file system item.</summary>
    public static string? Pick(IntPtr owner, bool folder)
    {
        ShortcutsNative.IFileOpenDialog? dialog = null;
        try
        {
            dialog = (ShortcutsNative.IFileOpenDialog)new ShortcutsNative.FileOpenDialog();
            var options = ShortcutsNative.FOS_FORCEFILESYSTEM | ShortcutsNative.FOS_PATHMUSTEXIST | ShortcutsNative.FOS_NOCHANGEDIR;
            options |= folder
                ? ShortcutsNative.FOS_PICKFOLDERS
                : ShortcutsNative.FOS_FILEMUSTEXIST | ShortcutsNative.FOS_NODEREFERENCELINKS;
            dialog.SetOptions(options);
            if (!folder && StartMenu() is { } start)
            {
                // Apps are easiest to find as their Start menu shortcuts; used until the
                // dialog remembers a folder of its own.
                dialog.SetDefaultFolder(start);
            }
            var shown = dialog.Show(owner);
            if (shown == ShortcutsNative.ErrorCancelled)
            {
                return null;
            }
            Marshal.ThrowExceptionForHR(shown);
            dialog.GetResult(out var item);
            item.GetDisplayName(ShortcutsNative.SIGDN_FILESYSPATH, out var name);
            try
            {
                return Marshal.PtrToStringUni(name);
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
            }
        }
        catch (Exception e)
        {
            Log.Write($"shortcut picker failed: {e.HResult:X8}");
            return null;
        }
        finally
        {
            if (dialog is not null)
            {
                Marshal.ReleaseComObject(dialog);
            }
        }
    }

    /// <summary>The Start menu's Programs folder for all users, where most apps put their shortcut.</summary>
    private static ShortcutsNative.IShellItem? StartMenu()
    {
        var path = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        if (path.Length == 0)
        {
            return null;
        }
        try
        {
            var id = ShortcutsNative.ShellItemId;
            ShortcutsNative.SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var item);
            return item;
        }
        catch (COMException)
        {
            return null;
        }
    }
}
