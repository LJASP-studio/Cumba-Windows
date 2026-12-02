using System.Runtime.InteropServices;
using System.Text;

namespace Cumba.Interop;

/// <summary>
/// The app in front, for the clipboard history's card icons (the Mac's frontmost app): a
/// packaged app by its app ID ("aumid:…"), any other by its program's path. Documented calls
/// only; nothing is kept beyond the item it belongs to, nor logged.
/// </summary>
internal static class ForegroundApp
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ErrorSuccess = 0;
    /// <summary>Prefix of the keys of packaged apps; FileIcons reads their logos.</summary>
    public const string AppIdPrefix = "aumid:";

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr data);

    /// <summary>Null for Cumba itself or when Windows doesn't say.</summary>
    public static string? Current()
    {
        try
        {
            var window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var process) == 0)
            {
                return null;
            }
            var path = ProgramPath(process);
            // A Store app's window belongs to its frame host; the app owns a window inside it.
            if (path is not null && Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                var host = process;
                EnumChildWindows(window, (child, _) =>
                {
                    if (GetWindowThreadProcessId(child, out var owner) != 0 && owner != host)
                    {
                        process = owner;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                path = process == host ? null : ProgramPath(process);
            }
            if (process == (uint)Environment.ProcessId)
            {
                return null;
            }
            return AppId(process) is { } id ? AppIdPrefix + id : path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ProgramPath(uint process)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, process);
        if (handle == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? buffer.ToString(0, (int)size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string? AppId(uint process)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, process);
        if (handle == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var buffer = new StringBuilder(256);
            var length = (uint)buffer.Capacity;
            return GetApplicationUserModelId(handle, ref length, buffer) == ErrorSuccess ? buffer.ToString() : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr data);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, StringBuilder? id);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
