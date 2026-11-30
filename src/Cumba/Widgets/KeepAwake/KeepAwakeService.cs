using Cumba.Core.KeepAwake;
using Cumba.Core.Live;
using Cumba.Core.Themes;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets;

/// <summary>
/// Keep Awake behind every Keep Awake widget, app-wide: on for one of the Mac's lengths or
/// until turned off, shown beside the notch with its time left or "On". One timer at the end
/// turns it off (nothing polls). Taking the widget out of every tab turns it off, as on the Mac.
/// </summary>
internal sealed class KeepAwakeService
{
    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly TimerOptions options;
    private readonly UiTimer end;
    private readonly KeepAwakeState state = new();
    private readonly CountdownPeek countdownPeek = new();
    private readonly SymbolTextPeek onPeek = new();
    private AwakeHold? hold;

    public KeepAwakeService(DispatcherQueue queue, AppModel model, LiveActivities live, TimerOptions? options = null)
    {
        this.queue = queue;
        this.model = model;
        this.live = live;
        this.options = options ?? TimerOptions.Normal;
        end = new UiTimer(queue);
    }

    /// <summary>Raised on the UI thread when it turns on or off.</summary>
    public event Action? Changed;

    public bool IsOn => state.IsOn;

    /// <summary>End of a timed session; null while off or on until turned off.</summary>
    public DateTimeOffset? EndsAt => state.EndsAt;

    public void Start() => model.Changed += what =>
    {
        if ((what & ModelChange.Tabs) != 0 && !model.Layout.Contains(KeepAwakeWidget.Kind) && state.IsOn)
        {
            TurnOff();
        }
    };

    /// <param name="minutes">One of <see cref="KeepAwakeState.Durations"/>; null until turned off.</param>
    public void TurnOn(int? minutes)
    {
        Release();
        AwakeHold? started = null;
        started = AwakeHold.Begin(() => queue.Post("keep awake", () => Refused()));
        hold = started;
        var now = DateTimeOffset.UtcNow;
        state.TurnOn(minutes is { } m ? m * options.Minute : (TimeSpan?)null, now);
        if (state.EndsAt is { } endsAt)
        {
            end.Start(endsAt - now, () => Guard(EndIfDue));
        }
        ShowActivity();
        Changed?.Invoke();

        // Windows said no: the hold that asked is gone, so this session ends (the Mac stays off then).
        void Refused()
        {
            if (hold == started)
            {
                TurnOff();
            }
        }
    }

    public void TurnOff()
    {
        Release();
        state.TurnOff();
        live.Dismiss(KeepAwakeState.ActivityId);
        Changed?.Invoke();
    }

    private void Release()
    {
        end.Cancel();
        hold?.Release();
        hold = null;
    }

    private void EndIfDue()
    {
        var now = DateTimeOffset.UtcNow;
        if (state.IsDue(now))
        {
            TurnOff();
        }
        else if (state.EndsAt is { } endsAt)
        {
            // Woken a moment early: wait for the rest.
            end.Start(endsAt - now, () => Guard(EndIfDue));
        }
    }

    private void ShowActivity()
    {
        // The Mac's cup is orange beside the notch.
        var brush = SmallWidgetParts.ColorBrush(ThemeLook.SystemOrange);
        var name = model.Strings["Keep Awake"];
        PeekContent content;
        if (state.EndsAt is { } endsAt)
        {
            countdownPeek.Set(SmallWidgetGlyphs.Cup, name, endsAt, brush);
            content = countdownPeek;
        }
        else
        {
            onPeek.Set(SmallWidgetGlyphs.Cup, brush, model.Strings["On"], bold: false, name);
            content = onPeek;
        }
        live.Show(KeepAwakeState.ActivityId, LivePriority.KeepAwake, content);
    }

    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Write($"keep awake failed: {e}");
        }
    }
}
