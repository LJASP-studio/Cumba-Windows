using Cumba.Core.Timers;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// Wakes a countdown's text when the seconds it shows change: on the second's edge, once a
/// second at most, and only while the text is on screen. One one-shot timer; nothing polls.
/// </summary>
internal sealed class CountdownTicker
{
    /// <summary>Lands just past the edge, so the new second is the one shown.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMilliseconds(15);

    private readonly DispatcherQueueTimer timer;
    private readonly Action tick;
    private DateTimeOffset? endsAt;
    private bool shown;

    public CountdownTicker(DispatcherQueue queue, Action tick)
    {
        this.tick = tick;
        timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) => OnTick();
    }

    /// <summary>The end to count down to (null stops it) and whether its text is on screen.</summary>
    public void Set(DateTimeOffset? newEndsAt, bool isShown)
    {
        endsAt = newEndsAt;
        shown = isShown;
        Schedule();
    }

    private void OnTick()
    {
        try
        {
            tick();
        }
        catch (Exception e)
        {
            Log.Write($"countdown failed: {e}");
        }
        Schedule();
    }

    private void Schedule()
    {
        timer.Stop();
        if (!shown || endsAt is not { } end)
        {
            return;
        }
        if (CountdownText.NextChange(end - DateTimeOffset.UtcNow) is { } next)
        {
            timer.Interval = next + Margin;
            timer.Start();
        }
    }
}
