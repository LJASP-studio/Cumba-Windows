namespace Cumba.Core.Battery;

/// <summary>The battery as the Battery widget shows it.</summary>
/// <param name="Remaining">Until full while charging, until empty on battery; null while Windows has no estimate.</param>
public sealed record BatteryReading(int Percent, bool IsCharging, bool IsPluggedIn, TimeSpan? Remaining);

/// <summary>The Mac's Battery widget rules, kept here so they can be tested.</summary>
public static class BatteryRules
{
    /// <summary>The Mac's live activity id for "charging started".</summary>
    public const string ActivityId = "battery";

    /// <summary>How long the green bolt stays beside the notch after the charger is plugged in.</summary>
    public static readonly TimeSpan ChargingDuration = TimeSpan.FromSeconds(3);

    /// <summary>The level glyph turns red at this percentage or less, plugged in or not (the Mac's).</summary>
    public const int LowPercent = 20;

    /// <summary>Windows gives no real estimate beyond this; a larger value means "unknown".</summary>
    private static readonly TimeSpan LongestEstimate = TimeSpan.FromHours(100);

    public static bool IsLow(int percent) => percent <= LowPercent;

    /// <summary>The Mac's SF Symbol for the level: full with a bolt while charging, else one of five steps.</summary>
    public static string Symbol(BatteryReading reading) =>
        reading.IsPluggedIn && reading.IsCharging ? "battery.100percent.bolt" : reading.Percent switch
        {
            >= 88 => "battery.100percent",
            >= 63 => "battery.75percent",
            >= 38 => "battery.50percent",
            >= 13 => "battery.25percent",
            _ => "battery.0percent",
        };

    /// <summary>The charger went in between two readings: the moment for the green bolt.</summary>
    public static bool ChargerConnected(BatteryReading? before, BatteryReading? after) =>
        before is not null && after is not null && after.IsPluggedIn && !before.IsPluggedIn;

    /// <summary>
    /// The time to show: until full from the battery's charge rate while charging, Windows'
    /// own estimate until empty on battery, none when plugged in and not charging.
    /// </summary>
    /// <param name="discharge">PowerManager.RemainingDischargeTime.</param>
    public static TimeSpan? Remaining(
        bool isCharging, bool isPluggedIn, TimeSpan discharge, int? remainingMilliwattHours, int? fullMilliwattHours, int? chargeRateMilliwatts)
    {
        if (isCharging)
        {
            return TimeToFull(remainingMilliwattHours, fullMilliwattHours, chargeRateMilliwatts);
        }
        return isPluggedIn || discharge <= TimeSpan.Zero || discharge >= LongestEstimate ? null : discharge;
    }

    /// <summary>What's missing to full at the rate it charges now; null without a usable rate.</summary>
    public static TimeSpan? TimeToFull(int? remainingMilliwattHours, int? fullMilliwattHours, int? chargeRateMilliwatts)
    {
        if (remainingMilliwattHours is not { } remaining || fullMilliwattHours is not { } full
            || chargeRateMilliwatts is not { } rate || rate <= 0 || full <= remaining)
        {
            return null;
        }
        var time = TimeSpan.FromHours((double)(full - remaining) / rate);
        return time < LongestEstimate ? time : null;
    }
}
