namespace Cumba.Core.Notch;

/// <summary>A timer that fires once; starting it again replaces the earlier start.</summary>
public interface IOneShotTimer
{
    void Start(TimeSpan delay, Action elapsed);
    void Cancel();
}

/// <summary>
/// Drives the notch panel: feeds events to <see cref="NotchStateMachine"/> and runs its
/// timers. The window gives it a timer on the UI thread; tests give it a fake one.
/// </summary>
public sealed class NotchDriver
{
    private readonly NotchStateMachine machine = new();
    private readonly IOneShotTimer timer;

    public NotchDriver(IOneShotTimer timer)
    {
        this.timer = timer;
    }

    public NotchState State { get; private set; } = NotchState.Closed;

    /// <summary>Seconds the pointer must rest on the notch before the panel opens.</summary>
    public TimeSpan OpenDelay { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>Seconds after the pointer leaves before the panel closes.</summary>
    public TimeSpan CloseDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    public bool IsPointerInside => machine.IsPointerInside;

    public bool OpensOnHover
    {
        get => machine.OpensOnHover;
        set => machine.OpensOnHover = value;
    }

    public bool IsShowingNotification
    {
        get => machine.IsShowingNotification;
        set => machine.IsShowingNotification = value;
    }

    public bool RestsClosed
    {
        get => machine.RestsClosed;
        set => machine.RestsClosed = value;
    }

    /// <summary>Raised after every state change, with the old and the new state.</summary>
    public event Action<NotchState, NotchState>? StateChanged;

    public void Send(NotchEvent e)
    {
        switch (machine.Handle(e))
        {
            case NotchEffect.CancelTimer:
                timer.Cancel();
                break;
            case NotchEffect.StartOpenTimer:
                timer.Start(OpenDelay, () => Send(NotchEvent.OpenDelayElapsed));
                break;
            case NotchEffect.StartCloseTimer:
                timer.Start(CloseDelay, () => Send(NotchEvent.CloseDelayElapsed));
                break;
        }
        if (machine.State != State)
        {
            var old = State;
            State = machine.State;
            StateChanged?.Invoke(old, State);
        }
    }
}
