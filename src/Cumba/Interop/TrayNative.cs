using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// Documented calls the tray needs: Windows' Share window for a desktop window
/// (IDataTransferManagerInterop, as Microsoft shows for WinUI 3) and showing a file selected
/// in File Explorer (SHOpenFolderAndSelectItems).
/// </summary>
internal static class TrayNative
{
    /// <summary>IID of IDataTransferManager.</summary>
    public static readonly Guid DataTransferManagerId = new(0xa5caee9b, 0x8708, 0x49d1, 0x8d, 0x36, 0x67, 0xd2, 0x5a, 0x8d, 0xa0, 0x0c);

    [ComImport]
    [Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow([In] IntPtr appWindow, [In] ref Guid riid);

        void ShowShareUIForWindow(IntPtr appWindow);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ILCreateFromPathW(string path);

    [DllImport("shell32.dll")]
    private static extern void ILFree(IntPtr pidl);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);

    /// <summary>
    /// Opens the item's folder in File Explorer with the item selected. Needs COM on the
    /// calling thread (a single-threaded apartment); false when the path can't be had.
    /// </summary>
    public static bool Reveal(string path)
    {
        var pidl = ILCreateFromPathW(path);
        if (pidl == IntPtr.Zero)
        {
            return false;
        }
        try
        {
            // With no items, the list itself names the one item to select in its parent folder.
            return SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0) >= 0;
        }
        finally
        {
            ILFree(pidl);
        }
    }
}
