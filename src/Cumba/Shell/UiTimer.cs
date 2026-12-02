using Cumba.Core.Notch;
using Microsoft.UI.Dispatching;

namespace Cumba.Shell;

/// <summary>
/// A one-shot timer on the UI thread's dispatcher (the notch driver's, the widgets' end
/// times). It remembers when it's due by the clock, so after sleep <see cref="Resumed"/>
/// fires the ones whose time came while the PC slept and re-arms the rest for what's left,
/// as the Mac's timers count the time asleep.
/// </summary>
internal sealed class UiTimer : IOneShotTimer
{
    /// <summary>Every timer waiting to fire; only touched on the UI thread.</summary>
    private static readonly HashSet<UiTimer> Armed = [];

    private readonly DispatcherQueueTimer timer;
    private Action? action;
    private DateTimeOffset dueAt;

    public UiTimer(DispatcherQueue queue)
    {
        timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            Armed.Remove(this);
            var run = action;
            action = null;
            run?.Invoke();
        };
    }

    /// <summary>The PC woke up: on the UI thread, re-measures every armed timer by the clock.</summary>
    public static void Resumed()
    {
        var now = DateTimeOffset.UtcNow;
        var count = 0;
        foreach (var armed in Armed.ToList())
        {
            armed.Arm(armed.dueAt - now);
            count++;
        }
        Log.Write($"resumed, {count} timers measured again");
    }

    public void Start(TimeSpan delay, Action elapsed)
    {
        action = elapsed;
        dueAt = DateTimeOffset.UtcNow + delay;
        Arm(delay);
        Armed.Add(this);
    }

    public void Cancel()
    {
        timer.Stop();
        action = null;
        Armed.Remove(this);
    }

    private void Arm(TimeSpan delay)
    {
        timer.Stop();
        timer.Interval = delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
        timer.Start();
    }
}
