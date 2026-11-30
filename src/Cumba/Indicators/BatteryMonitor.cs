using Cumba.Core.Indicators;
using Cumba.Shell;
using Windows.System.Power;
using BatteryStatus = Cumba.Core.Indicators.BatteryStatus;

namespace Cumba.Indicators;

/// <summary>
/// The battery from Windows' power manager, by its change events. Null on a machine without
/// a battery. <see cref="Changed"/> comes on Windows' threads.
/// </summary>
internal sealed class BatteryMonitor
{
    private readonly int? fake = LaunchOptions.Current.FakeBattery;
    private bool running;

    public event Action<BatteryStatus?>? Changed;

    public BatteryStatus? Status
    {
        get
        {
            if (fake is { } percent)
            {
                return new BatteryStatus(percent, IsCharging: false, IsPluggedIn: false);
            }
            if (PowerManager.BatteryStatus == Windows.System.Power.BatteryStatus.NotPresent)
            {
                return null;
            }
            return new BatteryStatus(
                PowerManager.RemainingChargePercent,
                PowerManager.BatteryStatus == Windows.System.Power.BatteryStatus.Charging,
                PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent);
        }
    }

    public void Start()
    {
        if (running)
        {
            return;
        }
        running = true;
        PowerManager.RemainingChargePercentChanged += OnChanged;
        PowerManager.BatteryStatusChanged += OnChanged;
        PowerManager.PowerSupplyStatusChanged += OnChanged;
    }

    public void Stop()
    {
        if (!running)
        {
            return;
        }
        running = false;
        PowerManager.RemainingChargePercentChanged -= OnChanged;
        PowerManager.BatteryStatusChanged -= OnChanged;
        PowerManager.PowerSupplyStatusChanged -= OnChanged;
    }

    private void OnChanged(object? sender, object e) => Changed?.Invoke(Status);
}
