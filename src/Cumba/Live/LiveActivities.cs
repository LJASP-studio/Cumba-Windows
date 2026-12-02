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
    private readonly DispatcherQueue queue;

    public LiveActivities(DispatcherQueue queue)
    {
        this.queue = queue;
        timer = new UiTimer(queue);
    }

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
        notifications.Remove(id);
        Refresh();
    }

    /// <summary>
    /// Shows an activity with a notification under the notch, as the Mac's: the notification
    /// folds after its own duration (later while the pointer rests on it); with a duration
    /// the activity then goes away that much after folding.
    /// </summary>
    public void Show(string id, LivePriority priority, PeekContent content, LiveNotification notification, TimeSpan? duration = null)
    {
        var now = DateTimeOffset.Now;
        center.Show(id, priority, now, null);
        contents[id] = content;
        notifications[id] = new Folding(notification, now + notification.Duration, priority, duration);
        Refresh();
    }

    public void Dismiss(string id)
    {
        contents.Remove(id);
        notifications.Remove(id);
        if (center.Dismiss(id))
        {
            Refresh();
        }
    }

    /// <summary>The notification under the activity on screen now; null when it has none or it folded.</summary>
    public LiveNotification? CurrentNotification { get; private set; }

    /// <summary>The pointer rests on the notch: an open notification stays open meanwhile.</summary>
    public bool IsPointerOver
    {
        get => isPointerOver;
        set
        {
            isPointerOver = value;
            if (!value)
            {
                Fold();
            }
        }
    }

    private sealed record Folding(LiveNotification Notification, DateTimeOffset FoldsAt, LivePriority Priority, TimeSpan? Then);

    private readonly Dictionary<string, Folding> notifications = [];
    private UiTimer? foldTimer;
    private bool isPointerOver;

    /// <summary>Folds the notifications whose time came, unless the pointer rests on the one shown.</summary>
    private void Fold()
    {
        var now = DateTimeOffset.Now;
        var changed = false;
        foreach (var (id, folding) in notifications.ToList())
        {
            if (folding.FoldsAt > now || (isPointerOver && folding.Notification == CurrentNotification))
            {
                continue;
            }
            notifications.Remove(id);
            if (folding.Then is { } then)
            {
                center.Show(id, folding.Priority, now, then);
            }
            changed = true;
        }
        if (changed)
        {
            Refresh();
        }
        else
        {
            ScheduleFold();
        }
    }

    private void ScheduleFold()
    {
        foldTimer ??= new UiTimer(queue);
        if (notifications.Count == 0)
        {
            foldTimer.Cancel();
            return;
        }
        var now = DateTimeOffset.Now;
        var next = notifications.Values.Min(f => f.FoldsAt);
        // While the pointer holds one open, checked once a second, as on the Mac.
        var wait = next > now ? next - now : TimeSpan.FromSeconds(1);
        foldTimer.Start(wait, Fold);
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
        foreach (var gone in notifications.Keys.Where(id => !center.Contains(id, now)).ToList())
        {
            notifications.Remove(gone);
        }
        var content = entry is null ? null : contents.GetValueOrDefault(entry.Id);
        var notification = entry is null ? null : notifications.GetValueOrDefault(entry.Id)?.Notification;
        if (content != Current || notification != CurrentNotification)
        {
            Current = content;
            CurrentNotification = notification;
            Changed?.Invoke();
        }
        if (notifications.Count > 0 || foldTimer is not null)
        {
            ScheduleFold();
        }
    }
}
