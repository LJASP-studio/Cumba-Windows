using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;
using static Cumba.Interop.KeepAwakeNative;

namespace Cumba.Widgets;

/// <summary>
/// Keeps the PC and its display awake until released, like the Mac's power assertion and
/// under the same name, "Cumba Keep Awake" (Windows lists it in powercfg /requests). Windows
/// also drops it if Cumba quits. No setting is changed.
/// </summary>
internal sealed class AwakeHold
{
    private const string Name = "Cumba Keep Awake";
    private static readonly IntPtr Invalid = new(-1);

    private IntPtr request;
    private IntPtr reason;
    private int releasedOnce;

    /// <param name="failed">Called at once when Windows refuses the request.</param>
    private AwakeHold(Action failed)
    {
        try
        {
            reason = Marshal.StringToHGlobalUni(Name);
            var context = new ReasonContext
            {
                Version = POWER_REQUEST_CONTEXT_VERSION,
                Flags = POWER_REQUEST_CONTEXT_SIMPLE_STRING,
                SimpleReasonString = reason,
            };
            request = PowerCreateRequest(ref context);
            if (request == Invalid || request == IntPtr.Zero
                || !PowerSetRequest(request, PowerRequestType.SystemRequired)
                || !PowerSetRequest(request, PowerRequestType.DisplayRequired))
            {
                Log.Write($"keep awake refused by Windows: {Marshal.GetLastPInvokeError()}");
                Close();
                failed();
                return;
            }
            Log.Write($"keep awake on");
        }
        catch (Exception e)
        {
            Log.Write($"keep awake failed: {e.GetType().Name} {e.Message}");
            Close();
            failed();
        }
    }

    public static AwakeHold Begin(Action failed) => new(failed);

    public void Release()
    {
        if (Interlocked.Exchange(ref releasedOnce, 1) != 0 || request == IntPtr.Zero)
        {
            return;
        }
        PowerClearRequest(request, PowerRequestType.DisplayRequired);
        PowerClearRequest(request, PowerRequestType.SystemRequired);
        Close();
        Log.Write($"keep awake off");
    }

    private void Close()
    {
        if (request != IntPtr.Zero && request != Invalid)
        {
            CloseHandle(request);
        }
        request = IntPtr.Zero;
        if (reason != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(reason);
            reason = IntPtr.Zero;
        }
    }
}
