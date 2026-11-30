using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// Documented Win32 calls the clipboard history needs: the clipboard change notification
/// (AddClipboardFormatListener on a message-only window), the clipboard's sequence number,
/// the formats apps use to keep a copy out of clipboard history, and the Screenshots known
/// folder.
/// </summary>
internal static class ClipboardNative
{
    public const uint WM_CLIPBOARDUPDATE = 0x031D;
    public static readonly IntPtr HWND_MESSAGE = new(-3);

    /// <summary>Windows' Pictures\Screenshots folder (FOLDERID_Screenshots).</summary>
    public static readonly Guid ScreenshotsFolder = new("b7bede81-df94-4682-a7d8-57a52620b86f");

    private const uint KF_FLAG_CREATE = 0x00008000;
    private const uint SHGFI_DISPLAYNAME = 0x000000200;

    /// <summary>
    /// Formats that mean "leave this out of clipboard history": the two Microsoft documents
    /// for its Cloud Clipboard, and "Clipboard Viewer Ignore", a name password managers have
    /// long used for the same.
    /// </summary>
    private static readonly Lazy<uint> Exclude = new(() => RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"));
    private static readonly Lazy<uint> ViewerIgnore = new(() => RegisterClipboardFormatW("Clipboard Viewer Ignore"));
    private static readonly Lazy<uint> CanIncludeInHistory = new(() => RegisterClipboardFormatW("CanIncludeInClipboardHistory"));

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr memory);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr memory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string path, uint attributes, ref SHFILEINFOW info, uint size, uint flags);

    /// <summary>
    /// Whether the app that copied marked it as private (passwords and the like). When the
    /// clipboard can't be opened to check, it counts as private: better a missed copy than a
    /// kept password.
    /// </summary>
    public static bool IsMarkedPrivate(IntPtr hwnd)
    {
        if (IsClipboardFormatAvailable(Exclude.Value) || IsClipboardFormatAvailable(ViewerIgnore.Value))
        {
            return true;
        }
        var format = CanIncludeInHistory.Value;
        if (!IsClipboardFormatAvailable(format))
        {
            return false;
        }
        if (!OpenClipboard(hwnd))
        {
            return true;
        }
        try
        {
            var handle = GetClipboardData(format);
            if (handle == IntPtr.Zero || GlobalSize(handle).ToUInt64() < 4)
            {
                return false;
            }
            var data = GlobalLock(handle);
            if (data == IntPtr.Zero)
            {
                return true;
            }
            try
            {
                // A DWORD of 0 asks to be left out; 1 asks to be kept.
                return Marshal.ReadInt32(data) == 0;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>The Screenshots folder, made if Windows hasn't yet; null when it can't be had (e.g. redirected and offline).</summary>
    public static string? ScreenshotsPath()
    {
        var id = ScreenshotsFolder;
        if (SHGetKnownFolderPath(ref id, KF_FLAG_CREATE, IntPtr.Zero, out var path) != 0)
        {
            if (path != IntPtr.Zero)
            {
                CoTaskMemFree(path);
            }
            return null;
        }
        try
        {
            return Marshal.PtrToStringUni(path);
        }
        finally
        {
            CoTaskMemFree(path);
        }
    }

    /// <summary>A folder's name as File Explorer shows it, in the user's language.</summary>
    public static string DisplayName(string path)
    {
        var info = new SHFILEINFOW();
        var ok = SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFOW>(), SHGFI_DISPLAYNAME) != IntPtr.Zero;
        return ok && !string.IsNullOrEmpty(info.szDisplayName) ? info.szDisplayName : Path.GetFileName(path.TrimEnd('\\'));
    }
}
