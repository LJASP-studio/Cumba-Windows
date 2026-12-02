using System.Runtime.InteropServices;
using Cumba.Core.Notch;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Notch;

/// <summary>A monitor and what the panel's display choice needs to know about it.</summary>
internal readonly record struct Display(IntPtr Monitor, string Device, bool IsPrimary, bool IsBuiltIn);

/// <summary>
/// The displays Windows has now, and the one the notch goes on for the "Show the Panel On"
/// setting: the laptop's own (or else the main one), the main one, or the one with the pointer.
/// </summary>
internal static class Displays
{
    public static IReadOnlyList<Display> All()
    {
        var builtIn = BuiltInDevices();
        var list = new List<Display>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfoEx(monitor, ref info))
            {
                list.Add(new Display(monitor, info.szDevice, (info.dwFlags & Native.MONITORINFOF_PRIMARY) != 0,
                    builtIn.Contains(info.szDevice)));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>The monitor for this choice; the primary one when nothing else is found.</summary>
    public static IntPtr Choose(PanelScreen choice)
    {
        var displays = All();
        int? pointer = null;
        if (choice == PanelScreen.Pointer && Native.GetCursorPos(out var point))
        {
            var under = Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST);
            var index = displays.ToList().FindIndex(d => d.Monitor == under);
            pointer = index >= 0 ? index : null;
        }
        var chosen = PanelScreens.Choose(displays.Select(d => new ScreenCandidate(d.IsPrimary, d.IsBuiltIn)).ToList(), choice, pointer);
        Log.Write($"display {choice}: {displays.Count} found, {displays.Count(d => d.IsBuiltIn)} built in, chose {chosen}");
        return chosen >= 0 ? displays[chosen].Monitor : Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY);
    }

    /// <summary>Whether any display is a laptop's own; Settings says where the panel goes without one.</summary>
    public static bool HasBuiltIn() => BuiltInDevices().Count > 0;

    /// <summary>
    /// The GDI names ("\\.\DISPLAY1") of the active displays connected inside the computer:
    /// an internal or embedded DisplayPort or UDI output, as a laptop's panel is.
    /// </summary>
    private static HashSet<string> BuiltInDevices()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (Native.GetDisplayConfigBufferSizes(Native.QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0)
            {
                return names;
            }
            var paths = new Native.DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new Native.DISPLAYCONFIG_MODE_INFO[modeCount];
            var result = Native.QueryDisplayConfig(Native.QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (result == Native.ERROR_INSUFFICIENT_BUFFER)
            {
                // A display came or went between the two calls.
                continue;
            }
            if (result != 0)
            {
                Log.Write($"displays: QueryDisplayConfig failed {result}");
                return names;
            }
            foreach (var path in paths.AsSpan(0, (int)pathCount))
            {
                if (path.targetInfo.outputTechnology is not (Native.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL
                    or Native.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
                    or Native.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED))
                {
                    continue;
                }
                var source = new Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    type = Native.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                    size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                    adapterId = path.sourceInfo.adapterId,
                    id = path.sourceInfo.id,
                };
                if (Native.DisplayConfigGetDeviceInfo(ref source) == 0 && !string.IsNullOrEmpty(source.viewGdiDeviceName))
                {
                    names.Add(source.viewGdiDeviceName);
                }
            }
            return names;
        }
        return names;
    }
}

/// <summary>
/// With "the display with the pointer", tells when the pointer is on another display than the
/// notch, from the cursor's location events (a WinEvent, which never holds up the pointer),
/// only while that choice is on.
/// </summary>
internal sealed class PointerDisplayWatcher : IDisposable
{
    private readonly Native.WinEventProc proc;
    private IntPtr hook;

    public PointerDisplayWatcher()
    {
        proc = OnEvent;
    }

    /// <summary>The notch's display now.</summary>
    public Func<IntPtr>? Current { get; set; }

    /// <summary>The pointer is on another display than <see cref="Current"/>.</summary>
    public event Action? Moved;

    public void Start()
    {
        if (hook != IntPtr.Zero)
        {
            return;
        }
        hook = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, proc,
            0, 0, Native.WINEVENT_OUTOFCONTEXT);
        Log.Write($"pointer display watcher hook={hook != IntPtr.Zero}");
    }

    public void Stop()
    {
        if (hook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(hook);
            hook = IntPtr.Zero;
        }
    }

    private void OnEvent(IntPtr hook, uint e, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != Native.OBJID_CURSOR)
        {
            return;
        }
        var monitor = PointerMonitor();
        if (monitor != IntPtr.Zero && Current is { } current && monitor != current())
        {
            Moved?.Invoke();
        }
    }

    private static IntPtr PointerMonitor() =>
        Native.GetCursorPos(out var point) ? Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST) : IntPtr.Zero;

    public void Dispose() => Stop();
}
