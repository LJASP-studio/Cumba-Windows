using Cumba.Core.KeepAwake;

namespace Cumba.Core.Tests;

public static class KeepAwakeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public static void TurnsOnForAWhileAndOff()
    {
        var state = new KeepAwakeState();
        state.TurnOn(TimeSpan.FromMinutes(30), T0);
        Expect.True(state.IsOn);
        Expect.Equal<DateTimeOffset?>(T0.AddMinutes(30), state.EndsAt);
        Expect.False(state.IsDue(T0.AddMinutes(29)));
        Expect.True(state.IsDue(T0.AddMinutes(30)));
        state.TurnOff();
        Expect.False(state.IsOn);
        Expect.Equal<DateTimeOffset?>(null, state.EndsAt);
        Expect.False(state.IsDue(T0.AddHours(1)));
    }

    [Test]
    public static void UntilTurnedOffHasNoEnd()
    {
        var state = new KeepAwakeState();
        state.TurnOn(null, T0);
        Expect.True(state.IsOn);
        Expect.Equal<DateTimeOffset?>(null, state.EndsAt);
        Expect.False(state.IsDue(T0.AddDays(2)));
    }

    [Test]
    public static void TheLengthsAreTheMacs()
    {
        Expect.SequenceEqual(new int?[] { 30, 60, 120, null }, KeepAwakeState.Durations);
        Expect.Equal("keepAwake", KeepAwakeState.ActivityId);
    }
}
