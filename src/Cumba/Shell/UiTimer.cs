using Cumba.Core.Notch;
using Microsoft.UI.Dispatching;

namespace Cumba.Shell;

/// <summary>The notch driver's one-shot timer on the UI thread's dispatcher.</summary>
internal sealed class UiTimer : IOneShotTimer
{
    private readonly DispatcherQueueTimer timer;
    private Action? action;

    public UiTimer(DispatcherQueue queue)
    {
        timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            var run = action;
            action = null;
            run?.Invoke();
        };
    }

    public void Start(TimeSpan delay, Action elapsed)
    {
        timer.Stop();
        action = elapsed;
        timer.Interval = delay;
        timer.Start();
    }

    public void Cancel()
    {
        timer.Stop();
        action = null;
    }
}
