namespace Cumba.Widgets;

/// <summary>How the timer, Pomodoro and Keep Awake count, for silent testing in the VM.</summary>
/// <param name="Minute">One minute; a second with --short-timers, so a 5-minute timer ends in 5 seconds.</param>
/// <param name="PlaysSounds">The short sound when a timer or a round ends; off with --silent.</param>
internal sealed record TimerOptions(TimeSpan Minute, bool PlaysSounds)
{
    public static TimerOptions Normal { get; } = new(TimeSpan.FromMinutes(1), PlaysSounds: true);
}
