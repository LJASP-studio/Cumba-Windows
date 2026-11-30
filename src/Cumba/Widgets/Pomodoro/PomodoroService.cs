using System.Text.Json.Nodes;
using Cumba.Core.Live;
using Cumba.Core.Pomodoro;
using Cumba.Core.Themes;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's Pomodoro rounds behind every Pomodoro widget, app-wide, so they keep going while
/// the panel is shut. One timer at the round's end (nothing polls) plays a short sound and
/// shows "Break time" or "Back to focus" beside the notch for 8 seconds, then starts the next
/// round when that setting is on. Finished focus rounds are counted per day in the settings.
/// Taking the widget out of every tab resets it, as on the Mac.
/// </summary>
internal sealed class PomodoroService
{
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly TimerOptions options;
    private readonly UiTimer end;
    private readonly PomodoroRounds rounds = new();
    private readonly CountdownPeek runningPeek = new();
    private readonly SymbolTextPeek endedPeek = new();

    public PomodoroService(DispatcherQueue queue, AppModel model, LiveActivities live, TimerOptions? options = null)
    {
        this.model = model;
        this.live = live;
        this.options = options ?? TimerOptions.Normal;
        end = new UiTimer(queue);
    }

    /// <summary>Raised on the UI thread when a round starts, pauses or ends, or a setting changes.</summary>
    public event Action? Changed;

    public PomodoroRound Round => rounds.Round;
    public int FinishedInSet => rounds.FinishedInSet;
    public bool IsRunning => rounds.Run.IsRunning;
    public DateTimeOffset? EndsAt => rounds.Run.EndsAt;
    public TimeSpan Remaining => rounds.Run.Remaining(Length, DateTimeOffset.UtcNow);

    /// <summary>The current round's whole length, from the settings.</summary>
    public TimeSpan Length => PomodoroLengths.From(model.Settings).MinutesOf(rounds.Round) * options.Minute;

    /// <summary>Focus rounds finished today.</summary>
    public int FinishedToday => (int)model.Settings.GetNumber(PomodoroKeys.CountKey(DateTime.Now), 0);

    private bool ContinuesAutomatically => model.Settings.GetFlag(PomodoroKeys.Continues, true);

    public static string Glyph(PomodoroRound round) => PomodoroRounds.IsBreak(round) ? SmallWidgetGlyphs.Break : SmallWidgetGlyphs.Focus;

    /// <summary>The round's name key: "Focus", "Short Break", "Long Break".</summary>
    public static string NameKey(PomodoroRound round) => round switch
    {
        PomodoroRound.ShortBreak => "Short Break",
        PomodoroRound.LongBreak => "Long Break",
        _ => "Focus",
    };

    public void Start() => model.Changed += OnModelChanged;

    /// <summary>Starts the round, or resumes it.</summary>
    public void Play() => Begin(dismissEnded: true);

    public void Pause()
    {
        if (rounds.Pause(DateTimeOffset.UtcNow))
        {
            end.Cancel();
            live.Dismiss(PomodoroRounds.RunningId);
            Changed?.Invoke();
        }
    }

    /// <summary>Ends the round early without counting it; the next one starts if this one was going.</summary>
    public void Skip()
    {
        end.Cancel();
        live.Dismiss(PomodoroRounds.RunningId);
        if (rounds.Skip())
        {
            Play();
        }
        else
        {
            Changed?.Invoke();
        }
    }

    public void Reset()
    {
        end.Cancel();
        rounds.Reset();
        live.Dismiss(PomodoroRounds.RunningId);
        live.Dismiss(PomodoroRounds.EndedId);
        Changed?.Invoke();
    }

    private void OnModelChanged(ModelChange what)
    {
        if ((what & ModelChange.Tabs) != 0 && !model.Layout.Contains(PomodoroWidget.Kind)
            && (!rounds.Run.IsStopped || rounds.Round != PomodoroRound.Focus || rounds.FinishedInSet > 0))
        {
            Reset();
        }
        if ((what & ModelChange.Widgets) != 0)
        {
            // A new length shows at once while stopped; today's count went up.
            Changed?.Invoke();
        }
    }

    /// <param name="dismissEnded">
    /// A start by hand clears "Break time"; the automatic start after a round keeps it for
    /// its 8 seconds (it outranks the countdown), so the round's end is seen.
    /// </param>
    private void Begin(bool dismissEnded)
    {
        var endsAt = rounds.Start(Length, DateTimeOffset.UtcNow);
        if (dismissEnded)
        {
            live.Dismiss(PomodoroRounds.EndedId);
        }
        runningPeek.Set(Glyph(rounds.Round), model.Strings[NameKey(rounds.Round)], endsAt);
        live.Show(PomodoroRounds.RunningId, LivePriority.TimerRunning, runningPeek);
        ScheduleEnd();
        Changed?.Invoke();
    }

    private void ScheduleEnd()
    {
        if (rounds.Run.EndsAt is { } endsAt)
        {
            var left = endsAt - DateTimeOffset.UtcNow;
            end.Start(left > TimeSpan.Zero ? left : TimeSpan.Zero, () => Guard(RoundEnded));
        }
    }

    private void RoundEnded()
    {
        if (!rounds.Run.IsDue(DateTimeOffset.UtcNow))
        {
            // Woken a moment early: wait for the rest.
            ScheduleEnd();
            return;
        }
        var ended = rounds.Round;
        if (rounds.Advance(countingFocus: true))
        {
            CountToday();
        }
        live.Dismiss(PomodoroRounds.RunningId);
        TimerSound.Play(options);
        var strings = model.Strings;
        endedPeek.Set(
            Glyph(rounds.Round), SmallWidgetParts.ColorBrush(ThemeLook.SystemOrange),
            strings[ended == PomodoroRound.Focus ? "Break time" : "Back to focus"], bold: true, strings[NameKey(rounds.Round)]);
        live.Show(PomodoroRounds.EndedId, LivePriority.TimerFinished, endedPeek, PomodoroRounds.EndedDuration);
        if (ContinuesAutomatically)
        {
            Begin(dismissEnded: false);
        }
        else
        {
            Changed?.Invoke();
        }
    }

    /// <summary>One more finished focus round today. Only today's count is ever shown, so older days' keys go.</summary>
    private void CountToday()
    {
        var key = PomodoroKeys.CountKey(DateTime.Now);
        model.Update(s =>
        {
            var next = s.WithValue(key, s.GetNumber(key, 0) + 1);
            var old = s.Extra
                .Select(p => p.Key)
                .Where(k => k.StartsWith(PomodoroKeys.CountPrefix, StringComparison.Ordinal) && k != key)
                .ToList();
            foreach (var gone in old)
            {
                next = next.WithValue(gone, (JsonNode?)null);
            }
            return next;
        }, ModelChange.Widgets);
    }

    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Write($"pomodoro failed: {e}");
        }
    }
}
