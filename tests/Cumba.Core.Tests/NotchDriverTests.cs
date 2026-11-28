using Cumba.Core.Notch;

namespace Cumba.Core.Tests;

/// <summary>A timer the test fires by hand.</summary>
internal sealed class FakeTimer : IOneShotTimer
{
    private Action? pending;

    public TimeSpan? Delay { get; private set; }
    public int Starts { get; private set; }

    public void Start(TimeSpan delay, Action elapsed)
    {
        Delay = delay;
        pending = elapsed;
        Starts++;
    }

    public void Cancel()
    {
        pending = null;
        Delay = null;
    }

    public bool IsRunning => pending is not null;

    public void Fire()
    {
        var action = pending;
        pending = null;
        Delay = null;
        action?.Invoke();
    }
}

public static class NotchDriverTests
{
    [Test]
    public static void HoverStartsTheOpenTimerWithTheOpenDelay()
    {
        var timer = new FakeTimer();
        var driver = new NotchDriver(timer) { OpenDelay = TimeSpan.FromMilliseconds(150) };
        driver.Send(NotchEvent.PointerEntered);
        Expect.Equal(TimeSpan.FromMilliseconds(150), timer.Delay);
        timer.Fire();
        Expect.Equal(NotchState.Expanded, driver.State);
    }

    [Test]
    public static void LeavingUsesTheCloseDelayAndReportsEachChange()
    {
        var timer = new FakeTimer();
        var driver = new NotchDriver(timer) { CloseDelay = TimeSpan.FromMilliseconds(400) };
        var changes = new List<(NotchState, NotchState)>();
        driver.StateChanged += (old, now) => changes.Add((old, now));
        driver.Send(NotchEvent.Clicked);
        driver.Send(NotchEvent.PointerExited);
        Expect.Equal(TimeSpan.FromMilliseconds(400), timer.Delay);
        timer.Fire();
        Expect.SequenceEqual([(NotchState.Closed, NotchState.Expanded), (NotchState.Expanded, NotchState.Closed)], changes);
    }

    [Test]
    public static void MovingRestartsTheOpenTimer()
    {
        var timer = new FakeTimer();
        var driver = new NotchDriver(timer);
        driver.Send(NotchEvent.PointerEntered);
        driver.Send(NotchEvent.PointerMoved);
        driver.Send(NotchEvent.PointerMoved);
        Expect.Equal(3, timer.Starts);
        Expect.Equal(NotchState.Closed, driver.State);
    }

    [Test]
    public static void ReturningCancelsTheCloseTimer()
    {
        var timer = new FakeTimer();
        var driver = new NotchDriver(timer);
        driver.Send(NotchEvent.Clicked);
        driver.Send(NotchEvent.PointerExited);
        Expect.True(timer.IsRunning);
        driver.Send(NotchEvent.PointerEntered);
        Expect.False(timer.IsRunning);
    }

    [Test]
    public static void HundredOpenCloseCyclesEndClosedWithNoTimerLeft()
    {
        var timer = new FakeTimer();
        var driver = new NotchDriver(timer);
        var changes = 0;
        driver.StateChanged += (_, _) => changes++;
        for (var i = 0; i < 100; i++)
        {
            driver.Send(NotchEvent.PointerEntered);
            timer.Fire();
            driver.Send(NotchEvent.PointerExited);
            timer.Fire();
        }
        Expect.Equal(NotchState.Closed, driver.State);
        Expect.False(timer.IsRunning);
        Expect.Equal(200, changes);
    }
}
