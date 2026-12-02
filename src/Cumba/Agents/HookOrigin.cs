using System.Runtime.InteropServices;

namespace Cumba.Agents;

/// <summary>
/// Finds the window an agent runs in. First the console the agent writes to: a classic
/// console's own window, or the Windows Terminal window that owns the hidden window of its
/// pseudo console (Windows Terminal keeps all its windows in one process, so the process
/// alone can't tell which). Without a console window it walks up from the hook's process
/// through its parents (the agent, the shell, the terminal or editor) to the first one with
/// a visible top-level window, e.g. VS Code.
/// </summary>
internal static class HookOrigin
{
    private const int MaxDepth = 16;

    public static AgentOrigin Find()
    {
        try
        {
            var parents = Processes();
            if (ConsoleOrigin(parents) is { } console)
            {
                return console;
            }
            var windows = WindowsByProcess();
            var pid = (uint)Environment.ProcessId;
            for (var i = 0; i < MaxDepth && parents.TryGetValue(pid, out var entry); i++)
            {
                pid = entry.Parent;
                if (pid == 0 || !parents.TryGetValue(pid, out var parent))
                {
                    break;
                }
                if (windows.TryGetValue(pid, out var window))
                {
                    return new AgentOrigin(window, Path.GetFileNameWithoutExtension(parent.Exe));
                }
            }
        }
        catch (Exception)
        {
            // An unknown origin only hides the Open button.
        }
        return AgentOrigin.None;
    }

    /// <summary>
    /// Attaches to each parent's console in turn (the hook itself has none) and takes the
    /// first one that shows on screen. The shell a hook runs in may have a console without a
    /// window of its own; the agent's, further up, is the terminal's.
    /// </summary>
    private static AgentOrigin? ConsoleOrigin(Dictionary<uint, (uint Parent, string Exe)> parents)
    {
        // Attaching may point the standard handles at the console; the event came in and the
        // answer goes out on the pipes the agent gave, so those are put back each time.
        var saved = new[] { HookNative.STD_INPUT_HANDLE, HookNative.STD_OUTPUT_HANDLE, HookNative.STD_ERROR_HANDLE }
            .Select(kind => (Kind: kind, Handle: HookNative.GetStdHandle(kind))).ToArray();
        var pid = (uint)Environment.ProcessId;
        for (var i = 0; i < MaxDepth && parents.TryGetValue(pid, out var entry); i++)
        {
            pid = entry.Parent;
            if (pid == 0 || !parents.ContainsKey(pid) || !HookNative.AttachConsole(pid))
            {
                continue;
            }
            var console = HookNative.GetConsoleWindow();
            HookNative.FreeConsole();
            foreach (var (kind, handle) in saved)
            {
                HookNative.SetStdHandle(kind, handle);
            }
            if (console == 0)
            {
                continue;
            }
            // A pseudo console's window is owned by the terminal's window (and may mirror its
            // visibility, so being visible doesn't make it the one to bring forward).
            var window = HookNative.GetAncestor(console, HookNative.GA_ROOTOWNER);
            if (window == 0)
            {
                window = console;
            }
            if (HookNative.IsWindowVisible(window))
            {
                HookNative.GetWindowThreadProcessId(window, out var owner);
                return new AgentOrigin(window, parents.TryGetValue(owner, out var app) ? Path.GetFileNameWithoutExtension(app.Exe) : null);
            }
        }
        return null;
    }

    internal static Dictionary<uint, (uint Parent, string Exe)> Processes()
    {
        var result = new Dictionary<uint, (uint, string)>();
        var snapshot = HookNative.CreateToolhelp32Snapshot(HookNative.TH32CS_SNAPPROCESS, 0);
        if (snapshot == HookNative.InvalidHandle)
        {
            return result;
        }
        try
        {
            var entry = new HookNative.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<HookNative.PROCESSENTRY32W>() };
            for (var ok = HookNative.Process32FirstW(snapshot, ref entry); ok; ok = HookNative.Process32NextW(snapshot, ref entry))
            {
                result[entry.th32ProcessID] = (entry.th32ParentProcessID, entry.szExeFile);
            }
        }
        finally
        {
            HookNative.CloseHandle(snapshot);
        }
        return result;
    }

    /// <summary>The first visible, titled, unowned top-level window of each process.</summary>
    private static Dictionary<uint, nint> WindowsByProcess()
    {
        var result = new Dictionary<uint, nint>();
        HookNative.EnumWindows((hwnd, _) =>
        {
            if (HookNative.IsWindowVisible(hwnd) && HookNative.GetWindow(hwnd, HookNative.GW_OWNER) == 0 && HookNative.GetWindowTextLengthW(hwnd) > 0)
            {
                HookNative.GetWindowThreadProcessId(hwnd, out var pid);
                result.TryAdd(pid, hwnd);
            }
            return true;
        }, 0);
        return result;
    }
}

/// <summary>Process and window lookups for <see cref="HookOrigin"/> (documented Win32).</summary>
internal static class HookNative
{
    public const uint TH32CS_SNAPPROCESS = 0x2;
    public const uint GW_OWNER = 4;
    public const uint GA_ROOTOWNER = 3;
    public const int STD_INPUT_HANDLE = -10;
    public const int STD_OUTPUT_HANDLE = -11;
    public const int STD_ERROR_HANDLE = -12;
    public static readonly nint InvalidHandle = -1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public nint th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    public delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Process32FirstW(nint snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Process32NextW(nint snapshot, ref PROCESSENTRY32W entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(nint handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    public static extern nint GetWindow(nint hwnd, uint command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextLengthW(nint hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern nint GetAncestor(nint hwnd, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachConsole(uint processId);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    public static extern nint GetConsoleWindow();

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint GetStdHandle(int kind);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetStdHandle(int kind, nint handle);
}
