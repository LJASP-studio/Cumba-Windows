using Cumba.Core.Battery;
using Cumba.Core.Live;
using Cumba.Core.Themes;
using Cumba.Indicators;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using BatteryStatus = Cumba.Core.Indicators.BatteryStatus;

namespace Cumba.Widgets;

/// <summary>
/// The battery for the Battery widgets, from the low-battery indicator's monitor (Windows'
/// power manager, by its change events), plus the time Windows estimates. Plugging in the
/// charger shows a short green bolt beside the notch, as on the Mac. It listens only while a
/// tab holds the widget, as the Mac's widget exists only then.
/// </summary>
internal sealed class BatteryService
{
    /// <summary>With --fake-battery: an on-battery estimate, so the widget's time line shows.</summary>
    private static readonly TimeSpan FakeTimeLeft = TimeSpan.FromMinutes(135);

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly BatteryMonitor monitor;
    private readonly TimeSpan? fakeChargerAfter;
    private readonly UiTimer fakeCharger;
    private readonly SymbolTextPeek chargingPeek = new();
    private Windows.Devices.Power.Battery? aggregate;
    private bool listening;

    /// <param name="monitor">
    /// The monitor the low-battery indicator uses. Start and Stop here must not end the
    /// indicator's events, so a shared monitor has to count its users (see the report).
    /// </param>
    /// <param name="fakeChargerAfter">With --fake-charger: the charger "goes in" this long after the widget starts listening.</param>
    public BatteryService(DispatcherQueue queue, AppModel model, LiveActivities live, BatteryMonitor monitor, TimeSpan? fakeChargerAfter = null)
    {
        this.queue = queue;
        this.model = model;
        this.live = live;
        this.monitor = monitor;
        this.fakeChargerAfter = fakeChargerAfter;
        fakeCharger = new UiTimer(queue);
        monitor.Changed += status =>
        {
            // A shared monitor also runs for the low-battery indicator alone.
            if (!listening)
            {
                return;
            }
            // On Windows' thread: the time estimate is read here too, off the UI thread.
            var reading = Read(status);
            queue.Post("battery widget", () => Update(reading));
        };
    }

    /// <summary>Raised on the UI thread when the reading changes.</summary>
    public event Action? Changed;

    /// <summary>Null on a PC without a battery, and until the first reading.</summary>
    public BatteryReading? Reading { get; private set; }

    /// <summary>The first reading came in; until then the widget doesn't say "No battery".</summary>
    public bool HasRead { get; private set; }

    public void Start()
    {
        Apply();
        model.Changed += what =>
        {
            if ((what & ModelChange.Tabs) != 0)
            {
                Apply();
            }
        };
    }

    private void Apply()
    {
        var wanted = model.Layout.Contains(BatteryWidget.Kind);
        if (wanted == listening)
        {
            return;
        }
        listening = wanted;
        if (wanted)
        {
            monitor.Start();
            ListenForEstimates(true);
            Task.Run(() =>
            {
                var reading = Read(monitor.Status);
                queue.Post("battery widget", () => Update(reading));
            });
            if (fakeChargerAfter is { } delay)
            {
                fakeCharger.Start(delay, PlugInFakeCharger);
            }
        }
        else
        {
            monitor.Stop();
            ListenForEstimates(false);
            fakeCharger.Cancel();
            live.Dismiss(BatteryRules.ActivityId);
            Reading = null;
            HasRead = false;
        }
    }

    /// <summary>
    /// The time left changes without the percentage: Windows' estimate and the battery's
    /// report (its charge rate) have events of their own, as the Mac's power source does.
    /// </summary>
    private void ListenForEstimates(bool on)
    {
        try
        {
            if (on)
            {
                Windows.System.Power.PowerManager.RemainingDischargeTimeChanged += OnEstimateChanged;
                aggregate = Windows.Devices.Power.Battery.AggregateBattery;
                aggregate.ReportUpdated += OnReportUpdated;
            }
            else
            {
                Windows.System.Power.PowerManager.RemainingDischargeTimeChanged -= OnEstimateChanged;
                if (aggregate is not null)
                {
                    aggregate.ReportUpdated -= OnReportUpdated;
                    aggregate = null;
                }
            }
        }
        catch (Exception e)
        {
            Log.Write($"battery estimate events unavailable: {e.GetType().Name}");
        }
    }

    private void OnReportUpdated(Windows.Devices.Power.Battery sender, object args) => OnEstimateChanged(sender, args);

    /// <summary>On Windows' thread, like the monitor's events.</summary>
    private void OnEstimateChanged(object? sender, object args)
    {
        if (!listening)
        {
            return;
        }
        var reading = Read(monitor.Status);
        queue.Post("battery widget", () => Update(reading));
    }

    /// <summary>The widget's reading from the indicator's status; off the UI thread.</summary>
    private static BatteryReading? Read(BatteryStatus? status)
    {
        if (status is null)
        {
            return null;
        }
        TimeSpan? remaining = null;
        try
        {
            if (LaunchOptions.Current.FakeBattery is not null)
            {
                remaining = status.IsPluggedIn ? null : FakeTimeLeft;
            }
            else if (status.IsCharging)
            {
                var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
                remaining = BatteryRules.Remaining(
                    isCharging: true, status.IsPluggedIn, TimeSpan.Zero, report.RemainingCapacityInMilliwattHours,
                    report.FullChargeCapacityInMilliwattHours, report.ChargeRateInMilliwatts);
            }
            else
            {
                remaining = BatteryRules.Remaining(
                    isCharging: false, status.IsPluggedIn, Windows.System.Power.PowerManager.RemainingDischargeTime, null, null, null);
            }
        }
        catch (Exception e)
        {
            Log.Write($"battery time unavailable: {e.GetType().Name}");
        }
        return new BatteryReading(status.Percent, status.IsCharging, status.IsPluggedIn, remaining);
    }

    private void Update(BatteryReading? reading)
    {
        if (!listening)
        {
            return;
        }
        var before = Reading;
        var first = !HasRead;
        Reading = reading;
        HasRead = true;
        if (!first && BatteryRules.ChargerConnected(before, reading))
        {
            ShowCharging(reading!);
        }
        if (first || before != reading)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>The Mac's "charging started": a green bolt and the percentage for 3 seconds.</summary>
    private void ShowCharging(BatteryReading reading)
    {
        var percent = (reading.Percent / 100.0).ToString("P0", model.Strings.Culture);
        chargingPeek.Set(
            SmallWidgetGlyphs.Bolt, SmallWidgetParts.ColorBrush(ThemeLook.SystemGreen), percent, bold: false, model.Strings["Battery"]);
        live.Show(BatteryRules.ActivityId, LivePriority.Battery, chargingPeek, BatteryRules.ChargingDuration);
    }

    private void PlugInFakeCharger()
    {
        var percent = Reading?.Percent ?? LaunchOptions.Current.FakeBattery ?? 15;
        Update(new BatteryReading(percent, IsCharging: true, IsPluggedIn: true, TimeSpan.FromMinutes(50)));
    }
}
