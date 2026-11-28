namespace Cumba.Shell;

/// <summary>
/// One Cumba per user session. A second start doesn't open another notch; it asks the
/// running copy to show its Settings and quits.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\LJASP.Cumba";
    private const string SignalName = @"Local\LJASP.Cumba.ShowSettings";

    private readonly Mutex mutex;
    private readonly EventWaitHandle signal;
    private RegisteredWaitHandle? wait;

    private SingleInstance(Mutex mutex)
    {
        this.mutex = mutex;
        signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);
    }

    public static SingleInstance? Current { get; private set; }

    public static SingleInstance? TryClaim()
    {
        var mutex = new Mutex(false, MutexName, out var created);
        if (!created)
        {
            mutex.Dispose();
            return null;
        }
        Current = new SingleInstance(mutex);
        return Current;
    }

    public static void SignalRunningCopy()
    {
        if (EventWaitHandle.TryOpenExisting(SignalName, out var running))
        {
            // This start has the foreground right; it lets the running copy bring Settings forward.
            Interop.Native.AllowSetForegroundWindow(Interop.Native.ASFW_ANY);
            running.Set();
            running.Dispose();
        }
    }

    /// <summary>Calls back on a pool thread whenever a second start asks for Settings.</summary>
    public void Listen(Action showSettings)
    {
        wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => showSettings(), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        wait?.Unregister(null);
        signal.Dispose();
        mutex.Dispose();
    }
}
