using Cumba.Core.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Live;

/// <summary>
/// The live activities beside the closed notch, on the UI thread: who shows what, and the one
/// on screen now (the Core's rules). A timed activity ends by a single timer at its end time,
/// not by polling.
/// </summary>
internal sealed class LiveActivities
{
    private readonly LiveActivityCenter center = new();
    private readonly Dictionary<string, PeekContent> contents = [];
    private readonly UiTimer timer;

    public LiveActivities(DispatcherQueue queue) => timer = new UiTimer(queue);

    /// <summary>The activity on screen now; null when none.</summary>
    public PeekContent? Current { get; private set; }

    /// <summary>Raised when another activity (or none) takes the place beside the notch.</summary>
    public event Action? Changed;

    /// <summary>
    /// Shows or renews an activity. Showing the same content again only renews its time, so a
    /// volume drag updates one view instead of building a new one per step.
    /// </summary>
    public void Show(string id, LivePriority priority, PeekContent content, TimeSpan? duration = null)
    {
        center.Show(id, priority, DateTimeOffset.Now, duration);
        contents[id] = content;
        Refresh();
    }

    public void Dismiss(string id)
    {
        contents.Remove(id);
        if (center.Dismiss(id))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var now = DateTimeOffset.Now;
        var entry = center.Current(now);
        foreach (var gone in contents.Keys.Where(id => !center.Contains(id, now)).ToList())
        {
            contents.Remove(gone);
        }
        if (center.NextChange(now) is { } next)
        {
            timer.Start(next - now, Refresh);
        }
        else
        {
            timer.Cancel();
        }
        var content = entry is null ? null : contents.GetValueOrDefault(entry.Id);
        if (content != Current)
        {
            Current = content;
            Changed?.Invoke();
        }
    }
}
