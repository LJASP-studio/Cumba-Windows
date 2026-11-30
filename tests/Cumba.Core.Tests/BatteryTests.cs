using Cumba.Core.Battery;

namespace Cumba.Core.Tests;

public static class BatteryTests
{
    private static BatteryReading Reading(int percent, bool charging = false, bool pluggedIn = false) =>
        new(percent, charging, pluggedIn, null);

    [Test]
    public static void TheSymbolFollowsTheMacsSteps()
    {
        Expect.Equal("battery.100percent", BatteryRules.Symbol(Reading(88)));
        Expect.Equal("battery.75percent", BatteryRules.Symbol(Reading(87)));
        Expect.Equal("battery.75percent", BatteryRules.Symbol(Reading(63)));
        Expect.Equal("battery.50percent", BatteryRules.Symbol(Reading(38)));
        Expect.Equal("battery.25percent", BatteryRules.Symbol(Reading(13)));
        Expect.Equal("battery.0percent", BatteryRules.Symbol(Reading(12)));
        Expect.Equal("battery.100percent.bolt", BatteryRules.Symbol(Reading(40, charging: true, pluggedIn: true)));
        // Plugged in but full: the level, not the bolt.
        Expect.Equal("battery.100percent", BatteryRules.Symbol(Reading(100, pluggedIn: true)));
        Expect.True(BatteryRules.IsLow(20));
        Expect.False(BatteryRules.IsLow(21));
    }

    [Test]
    public static void TheBoltShowsOnlyWhenTheChargerGoesIn()
    {
        Expect.True(BatteryRules.ChargerConnected(Reading(50), Reading(50, charging: true, pluggedIn: true)));
        Expect.False(BatteryRules.ChargerConnected(Reading(50, pluggedIn: true), Reading(51, charging: true, pluggedIn: true)));
        Expect.False(BatteryRules.ChargerConnected(Reading(50, pluggedIn: true), Reading(50)));
        // Not on the first reading, as the Mac needs an old and a new status.
        Expect.False(BatteryRules.ChargerConnected(null, Reading(50, charging: true, pluggedIn: true)));
        Expect.Equal(TimeSpan.FromSeconds(3), BatteryRules.ChargingDuration);
        Expect.Equal("battery", BatteryRules.ActivityId);
    }

    [Test]
    public static void TheTimeIsUntilFullWhileChargingAndUntilEmptyOnBattery()
    {
        var discharge = TimeSpan.FromMinutes(135);
        Expect.Equal<TimeSpan?>(discharge, BatteryRules.Remaining(false, false, discharge, null, null, null));
        // Half an hour to fill 10 Wh at 20 W.
        Expect.Equal<TimeSpan?>(TimeSpan.FromMinutes(30), BatteryRules.Remaining(true, true, discharge, 40_000, 50_000, 20_000));
        Expect.Equal<TimeSpan?>(null, BatteryRules.Remaining(true, true, discharge, 40_000, 50_000, -5_000));
        Expect.Equal<TimeSpan?>(null, BatteryRules.Remaining(true, true, discharge, null, 50_000, 20_000));
        Expect.Equal<TimeSpan?>(null, BatteryRules.Remaining(false, true, discharge, 50_000, 50_000, 0));
        // Windows' "unknown" is a huge value or none.
        Expect.Equal<TimeSpan?>(null, BatteryRules.Remaining(false, false, TimeSpan.FromSeconds(uint.MaxValue), null, null, null));
        Expect.Equal<TimeSpan?>(null, BatteryRules.Remaining(false, false, TimeSpan.Zero, null, null, null));
    }
}
