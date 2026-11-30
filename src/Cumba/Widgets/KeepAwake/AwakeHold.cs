using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>
/// Keeps the PC and its display awake until released, like the Mac's power assertion. Windows
/// ties the request (SetThreadExecutionState) to the thread that makes it, so a thread of its
/// own makes it, waits, and clears it before it ends; Windows also drops it if Cumba quits.
/// No setting is changed.
/// </summary>
internal sealed class AwakeHold
{
    private readonly ManualResetEventSlim released = new();
    private readonly Action failed;
    private int releasedOnce;

    /// <param name="failed">Called on the hold's own thread when Windows refuses the request.</param>
    private AwakeHold(Action failed)
    {
        this.failed = failed;
        var thread = new Thread(Hold) { IsBackground = true, Name = "Cumba Keep Awake" };
        thread.Start();
    }

    public static AwakeHold Begin(Action failed) => new(failed);

    public void Release()
    {
        if (Interlocked.Exchange(ref releasedOnce, 1) == 0)
        {
            released.Set();
        }
    }

    private void Hold()
    {
        try
        {
            var flags = KeepAwakeNative.ES_CONTINUOUS | KeepAwakeNative.ES_SYSTEM_REQUIRED | KeepAwakeNative.ES_DISPLAY_REQUIRED;
            if (KeepAwakeNative.SetThreadExecutionState(flags) == 0)
            {
                Log.Write($"keep awake refused by Windows");
                failed();
                return;
            }
            Log.Write($"keep awake on");
            released.Wait();
            KeepAwakeNative.SetThreadExecutionState(KeepAwakeNative.ES_CONTINUOUS);
            Log.Write($"keep awake off");
        }
        catch (Exception e)
        {
            Log.Write($"keep awake failed: {e.GetType().Name} {e.Message}");
        }
    }
}
