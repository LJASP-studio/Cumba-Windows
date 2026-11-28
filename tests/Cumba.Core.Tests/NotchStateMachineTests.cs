using Cumba.Core.Notch;

namespace Cumba.Core.Tests;

/// <summary>The Mac app's 18 cases (NotchStateMachineTests.swift), case for case.</summary>
public static class NotchStateMachineTests
{
    private static NotchStateMachine After(params NotchEvent[] events)
    {
        var machine = new NotchStateMachine();
        foreach (var e in events)
        {
            machine.Handle(e);
        }
        return machine;
    }

    [Test]
    public static void StartsClosed() => Expect.Equal(NotchState.Closed, new NotchStateMachine().State);

    [Test]
    public static void HoverOpensAfterTheDelay()
    {
        var machine = new NotchStateMachine();
        Expect.Equal(NotchEffect.StartOpenTimer, machine.Handle(NotchEvent.PointerEntered));
        Expect.Equal(NotchState.Closed, machine.State);
        machine.Handle(NotchEvent.OpenDelayElapsed);
        Expect.Equal(NotchState.Expanded, machine.State);
    }

    [Test]
    public static void LeavingBeforeTheOpenDelayKeepsItClosed()
    {
        var machine = After(NotchEvent.PointerEntered);
        Expect.Equal(NotchEffect.CancelTimer, machine.Handle(NotchEvent.PointerExited));
        machine.Handle(NotchEvent.OpenDelayElapsed);
        Expect.Equal(NotchState.Closed, machine.State);
    }

    [Test]
    public static void MovingInsideRestartsTheOpenDelay()
    {
        var machine = After(NotchEvent.PointerEntered);
        Expect.Equal(NotchEffect.StartOpenTimer, machine.Handle(NotchEvent.PointerMoved));
        Expect.Equal(NotchState.Closed, machine.State);
    }

    [Test]
    public static void MovingOutsideOrWhileOpenDoesNothing()
    {
        Expect.Equal(NotchEffect.None, new NotchStateMachine().Handle(NotchEvent.PointerMoved));
        var open = After(NotchEvent.PointerEntered, NotchEvent.OpenDelayElapsed);
        Expect.Equal(NotchEffect.None, open.Handle(NotchEvent.PointerMoved));
    }

    [Test]
    public static void LeavingClosesAfterTheDelay()
    {
        var machine = After(NotchEvent.PointerEntered, NotchEvent.OpenDelayElapsed);
        Expect.Equal(NotchEffect.StartCloseTimer, machine.Handle(NotchEvent.PointerExited));
        Expect.Equal(NotchState.Expanded, machine.State);
        machine.Handle(NotchEvent.CloseDelayElapsed);
        Expect.Equal(NotchState.Closed, machine.State);
    }

    [Test]
    public static void ReturningBeforeTheCloseDelayKeepsItOpen()
    {
        var machine = After(NotchEvent.PointerEntered, NotchEvent.OpenDelayElapsed, NotchEvent.PointerExited);
        Expect.Equal(NotchEffect.CancelTimer, machine.Handle(NotchEvent.PointerEntered));
        machine.Handle(NotchEvent.CloseDelayElapsed);
        Expect.Equal(NotchState.Expanded, machine.State);
    }

    [Test]
    public static void ClickOnlyModeIgnoresHover()
    {
        var machine = new NotchStateMachine { OpensOnHover = false };
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PointerEntered));
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PointerMoved));
        machine.Handle(NotchEvent.Clicked);
        Expect.Equal(NotchState.Expanded, machine.State);
        Expect.Equal(NotchEffect.StartCloseTimer, machine.Handle(NotchEvent.PointerExited));
    }

    [Test]
    public static void AnOpenNotificationKeepsHoverFromOpeningThePanel()
    {
        var machine = new NotchStateMachine();
        machine.Handle(NotchEvent.LiveActivityStarted);
        machine.IsShowingNotification = true;
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PointerEntered));
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PointerMoved));
        machine.IsShowingNotification = false;
        Expect.Equal(NotchEffect.StartOpenTimer, machine.Handle(NotchEvent.PointerMoved));
    }

    [Test]
    public static void PreviewingTheClosedSizeRestsClosedDespiteALiveActivity()
    {
        var machine = new NotchStateMachine();
        machine.Handle(NotchEvent.LiveActivityStarted);
        Expect.Equal(NotchState.Peek, machine.State);
        machine.RestsClosed = true;
        machine.Handle(NotchEvent.Reset);
        Expect.Equal(NotchState.Closed, machine.State);
        machine.RestsClosed = false;
        machine.Handle(NotchEvent.Reset);
        Expect.Equal(NotchState.Peek, machine.State);
    }

    [Test]
    public static void ClickOpensImmediately()
    {
        var machine = After(NotchEvent.PointerEntered);
        Expect.Equal(NotchEffect.CancelTimer, machine.Handle(NotchEvent.Clicked));
        Expect.Equal(NotchState.Expanded, machine.State);
    }

    [Test]
    public static void PinnedPanelIgnoresThePointer()
    {
        var machine = After(NotchEvent.Clicked, NotchEvent.PinToggled);
        Expect.Equal(NotchState.Pinned, machine.State);
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PointerExited));
        machine.Handle(NotchEvent.CloseDelayElapsed);
        Expect.Equal(NotchState.Pinned, machine.State);
    }

    [Test]
    public static void UnpinningWithPointerOutsideStartsClosing()
    {
        var machine = After(NotchEvent.PointerEntered, NotchEvent.Clicked, NotchEvent.PinToggled, NotchEvent.PointerExited);
        Expect.Equal(NotchEffect.StartCloseTimer, machine.Handle(NotchEvent.PinToggled));
        Expect.Equal(NotchState.Expanded, machine.State);
        machine.Handle(NotchEvent.CloseDelayElapsed);
        Expect.Equal(NotchState.Closed, machine.State);
    }

    [Test]
    public static void UnpinningWithPointerInsideStaysOpen()
    {
        var machine = After(NotchEvent.PointerEntered, NotchEvent.Clicked, NotchEvent.PinToggled);
        Expect.Equal(NotchEffect.None, machine.Handle(NotchEvent.PinToggled));
        Expect.Equal(NotchState.Expanded, machine.State);
    }

    [Test]
    public static void LiveActivityPeeksAndClosesBackToPeek()
    {
        var machine = After(NotchEvent.LiveActivityStarted);
        Expect.Equal(NotchState.Peek, machine.State);
        foreach (var e in new[] { NotchEvent.PointerEntered, NotchEvent.OpenDelayElapsed, NotchEvent.PointerExited, NotchEvent.CloseDelayElapsed })
        {
            machine.Handle(e);
        }
        Expect.Equal(NotchState.Peek, machine.State);
        machine.Handle(NotchEvent.LiveActivityEnded);
        Expect.Equal(NotchState.Closed, machine.State);
    }

    [Test]
    public static void LiveActivityDoesNotCloseAnOpenPanel() =>
        Expect.Equal(NotchState.Expanded, After(NotchEvent.Clicked, NotchEvent.LiveActivityStarted).State);

    [Test]
    public static void ResetClosesEvenWhenPinned()
    {
        var machine = After(NotchEvent.PointerEntered, NotchEvent.Clicked, NotchEvent.PinToggled);
        Expect.Equal(NotchEffect.CancelTimer, machine.Handle(NotchEvent.Reset));
        Expect.Equal(NotchState.Closed, machine.State);
        Expect.False(machine.IsPointerInside);
    }

    [Test]
    public static void StaleTimersAreIgnored()
    {
        Expect.Equal(NotchState.Closed, After(NotchEvent.OpenDelayElapsed).State);
        Expect.Equal(NotchState.Expanded, After(NotchEvent.Clicked, NotchEvent.PointerEntered, NotchEvent.CloseDelayElapsed).State);
    }
}
