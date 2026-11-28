namespace Cumba.Core.Notch;

/// <summary>Visual state of the notch panel.</summary>
public enum NotchState
{
    /// <summary>Notch-sized and quiet.</summary>
    Closed,
    /// <summary>Small indicators on both sides of the notch for a live activity.</summary>
    Peek,
    /// <summary>Full panel, opened by hover or click.</summary>
    Expanded,
    /// <summary>Like <see cref="Expanded"/>, but stays open until unpinned.</summary>
    Pinned,
}

public static class NotchStateExtensions
{
    public static bool IsOpen(this NotchState state) => state is NotchState.Expanded or NotchState.Pinned;
}

public enum NotchEvent
{
    PointerEntered,
    PointerExited,
    /// <summary>
    /// The pointer moved while inside. Restarts the open delay, so the panel opens only once
    /// the pointer rests on the notch instead of passing over it.
    /// </summary>
    PointerMoved,
    Clicked,
    PinToggled,
    OpenDelayElapsed,
    CloseDelayElapsed,
    LiveActivityStarted,
    LiveActivityEnded,
    /// <summary>Close immediately, e.g. when paused or the screen goes away.</summary>
    Reset,
}

public enum NotchEffect
{
    None,
    StartOpenTimer,
    StartCloseTimer,
    CancelTimer,
}

/// <summary>
/// Pure transition logic for the notch panel, the same as the Mac app's. It knows nothing
/// about time: it asks for timers through <see cref="NotchEffect"/> and is told when they
/// fire, which keeps it deterministic and easy to test.
/// </summary>
public sealed class NotchStateMachine
{
    public NotchState State { get; private set; } = NotchState.Closed;
    public bool IsPointerInside { get; private set; }
    public bool HasLiveActivity { get; private set; }

    /// <summary>When false only a click opens the panel.</summary>
    public bool OpensOnHover { get; set; } = true;

    /// <summary>
    /// While a notification is open under the notch, resting on it doesn't open the panel, so
    /// its button can be clicked.
    /// </summary>
    public bool IsShowingNotification { get; set; }

    /// <summary>While the closed notch's size is previewed, it rests closed even with a live activity.</summary>
    public bool RestsClosed { get; set; }

    private bool HoverOpens => OpensOnHover && !IsShowingNotification;

    /// <summary>Where the panel goes when it closes.</summary>
    private NotchState RestingState => HasLiveActivity && !RestsClosed ? NotchState.Peek : NotchState.Closed;

    public NotchEffect Handle(NotchEvent e)
    {
        switch (e)
        {
            case NotchEvent.PointerEntered:
                IsPointerInside = true;
                return State switch
                {
                    NotchState.Closed or NotchState.Peek => HoverOpens ? NotchEffect.StartOpenTimer : NotchEffect.None,
                    NotchState.Expanded => NotchEffect.CancelTimer,
                    _ => NotchEffect.None,
                };

            case NotchEvent.PointerExited:
                IsPointerInside = false;
                return State switch
                {
                    NotchState.Closed or NotchState.Peek => NotchEffect.CancelTimer,
                    NotchState.Expanded => NotchEffect.StartCloseTimer,
                    _ => NotchEffect.None,
                };

            case NotchEvent.PointerMoved:
                return IsPointerInside && !State.IsOpen() && HoverOpens ? NotchEffect.StartOpenTimer : NotchEffect.None;

            case NotchEvent.Clicked:
                if (State.IsOpen())
                {
                    return NotchEffect.None;
                }
                State = NotchState.Expanded;
                return NotchEffect.CancelTimer;

            case NotchEvent.PinToggled:
                switch (State)
                {
                    case NotchState.Expanded:
                        State = NotchState.Pinned;
                        return NotchEffect.CancelTimer;
                    case NotchState.Pinned:
                        State = NotchState.Expanded;
                        return IsPointerInside ? NotchEffect.None : NotchEffect.StartCloseTimer;
                    default:
                        return NotchEffect.None;
                }

            case NotchEvent.OpenDelayElapsed:
                if (!State.IsOpen() && IsPointerInside)
                {
                    State = NotchState.Expanded;
                }
                return NotchEffect.None;

            case NotchEvent.CloseDelayElapsed:
                if (State == NotchState.Expanded && !IsPointerInside)
                {
                    State = RestingState;
                }
                return NotchEffect.None;

            case NotchEvent.LiveActivityStarted:
            case NotchEvent.LiveActivityEnded:
                HasLiveActivity = e == NotchEvent.LiveActivityStarted;
                if (!State.IsOpen())
                {
                    State = RestingState;
                }
                return NotchEffect.None;

            case NotchEvent.Reset:
                IsPointerInside = false;
                State = RestingState;
                return NotchEffect.CancelTimer;

            default:
                return NotchEffect.None;
        }
    }
}
