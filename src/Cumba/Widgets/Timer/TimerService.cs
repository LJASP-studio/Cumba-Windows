using Cumba.Core.Live;
using Cumba.Core.Themes;
using Cumba.Core.Timers;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// The timer behind every Timer widget, app-wide, so it keeps counting while the panel is
/// shut. While it runs its countdown is beside the notch; one timer at the end time finishes
/// it (nothing polls), then "Done" stays there for 10 seconds with a short sound. Taking the
/// widget out of every tab resets it, as the Mac's widget does when it's removed.
/// </summary>
internal sealed class TimerService
{
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly TimerOptions options;
    private readonly UiTimer end;
    private readonly CountdownTimer timer;
    private readonly CountdownPeek runningPeek = new();
    private readonly SymbolTextPeek finishedPeek = new();

    public TimerService(DispatcherQueue queue, AppModel model, LiveActivities live, TimerOptions? options = null)
    {
        this.model = model;
        this.live = live;
        this.options = options ?? TimerOptions.Normal;
        end = new UiTimer(queue);
        timer = new CountdownTimer(CountdownTimer.DefaultMinutes * this.options.Minute);
    }

    /// <summary>Raised on the UI thread when the timer starts, pauses, ends or gets a new length.</summary>
    public event Action? Changed;

    public CountdownPhase Phase => timer.Phase;
    public bool IsActive => timer.IsActive;
    public DateTimeOffset? EndsAt => timer.Run.EndsAt;
    public TimeSpan Remaining => timer.Remaining(DateTimeOffset.UtcNow);

    /// <summary>The preset of this many minutes is the length picked.</summary>
    public bool IsSelected(int minutes) => timer.Length == minutes * options.Minute;

    public void Start() => model.Changed += what =>
    {
        if ((what & ModelChange.Tabs) != 0 && !model.Layout.Contains(TimerWidget.Kind) && timer.Phase != CountdownPhase.Idle)
        {
            Reset();
        }
    };

    public void Select(int minutes)
    {
        if (timer.Select(minutes * options.Minute))
        {
            live.Dismiss(CountdownTimer.FinishedId);
            Changed?.Invoke();
        }
    }

    /// <summary>Starts, or resumes a paused timer.</summary>
    public void Play()
    {
        var endsAt = timer.Start(DateTimeOffset.UtcNow);
        live.Dismiss(CountdownTimer.FinishedId);
        runningPeek.Set(SmallWidgetGlyphs.Timer, model.Strings["Timer"], endsAt);
        live.Show(CountdownTimer.RunningId, LivePriority.TimerRunning, runningPeek);
        ScheduleEnd();
        Changed?.Invoke();
    }

    public void Pause()
    {
        if (timer.Pause(DateTimeOffset.UtcNow))
        {
            end.Cancel();
            live.Dismiss(CountdownTimer.RunningId);
            Changed?.Invoke();
        }
    }

    public void Reset()
    {
        timer.Reset();
        end.Cancel();
        live.Dismiss(CountdownTimer.RunningId);
        live.Dismiss(CountdownTimer.FinishedId);
        Changed?.Invoke();
    }

    private void ScheduleEnd()
    {
        if (timer.Run.EndsAt is { } endsAt)
        {
            var left = endsAt - DateTimeOffset.UtcNow;
            end.Start(left > TimeSpan.Zero ? left : TimeSpan.Zero, () => Guard(Finish));
        }
    }

    private void Finish()
    {
        if (!timer.Finish(DateTimeOffset.UtcNow))
        {
            // Woken a moment early: wait for the rest.
            ScheduleEnd();
            return;
        }
        live.Dismiss(CountdownTimer.RunningId);
        TimerSound.Play(options);
        finishedPeek.Set(
            SmallWidgetGlyphs.Timer, SmallWidgetParts.ColorBrush(ThemeLook.SystemOrange), model.Strings["Done"], bold: true, model.Strings["Timer"]);
        live.Show(CountdownTimer.FinishedId, LivePriority.TimerFinished, finishedPeek, CountdownTimer.FinishedDuration);
        Changed?.Invoke();
    }

    /// <summary>A timer's callback runs on the dispatcher, where an exception would end the app.</summary>
    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Write($"timer failed: {e}");
        }
    }
}
