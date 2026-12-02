namespace Cumba.Core.Indicators;

/// <summary>The symbol beside a volume or brightness bar; the Mac's SF Symbols, drawn on Windows.</summary>
public enum LevelGlyph
{
    SpeakerSlash,
    SpeakerWave1,
    SpeakerWave2,
    SpeakerWave3,
    SunMin,
    SunMax,
}

/// <summary>The battery as Windows reports it.</summary>
public sealed record BatteryStatus(int Percent, bool IsCharging, bool IsPluggedIn)
{
    public const int LowPercent = 20;

    /// <summary>Low until the charger is plugged in, as on the Mac.</summary>
    public bool IsLow => !IsPluggedIn && Percent <= LowPercent;
}

/// <summary>Microphone and camera use, for the privacy dots.</summary>
public readonly record struct PrivacyState(bool Microphone, bool Camera)
{
    public bool Any => Microphone || Camera;
}

/// <summary>
/// The Mac's brightness filter: a change smaller than 1/40 from the last reading doesn't
/// show, so automatic brightness doesn't keep bringing the indicator up.
/// </summary>
public sealed class BrightnessFilter
{
    public const double MinimumStep = 1 / 40.0;

    private double? last;

    /// <summary>Whether this reading shows; every reading becomes the last one, shown or not.</summary>
    public bool Shows(double level)
    {
        var shows = last is not { } previous || Math.Abs(level - previous) >= MinimumStep;
        last = level;
        return shows;
    }

    /// <summary>Forgets the last reading, as when the indicator is switched off.</summary>
    public void Reset() => last = null;
}

/// <summary>A volume key Cumba takes when it replaces the system's volume indicator.</summary>
public enum VolumeKey
{
    Up,
    Down,
    Mute,
}

/// <summary>The volume keys' step: Windows' own 2 % a press.</summary>
public static class VolumeSteps
{
    public const double Step = 0.02;

    public static double Next(double level, bool up) =>
        Math.Clamp(Math.Round(level + (up ? Step : -Step), 2), 0, 1);
}

/// <summary>The Mac's indicator rules, kept here so they can be tested.</summary>
public static class IndicatorMath
{
    /// <summary>How long a volume or brightness change stays beside the notch.</summary>
    public static readonly TimeSpan LevelDuration = TimeSpan.FromSeconds(1.5);

    public const string VolumeId = "volume";
    public const string BrightnessId = "brightness";
    public const string PrivacyId = "privacy";
    public const string LowBatteryId = "lowBattery";
    public const string MediaId = "media";

    /// <summary>A muted speaker shows as empty.</summary>
    public static double ShownVolume(double volume, bool muted) => muted ? 0 : Math.Clamp(volume, 0, 1);

    public static LevelGlyph Speaker(double volume) => volume switch
    {
        <= 0 => LevelGlyph.SpeakerSlash,
        < 0.34 => LevelGlyph.SpeakerWave1,
        < 0.67 => LevelGlyph.SpeakerWave2,
        _ => LevelGlyph.SpeakerWave3,
    };

    public static LevelGlyph Sun(double brightness) => brightness < 0.5 ? LevelGlyph.SunMin : LevelGlyph.SunMax;

    /// <summary>The filled part of a level bar: empty at zero, otherwise never thinner than its own height.</summary>
    public static double FillWidth(double level, double width, double minimum = 7)
    {
        var fraction = Math.Clamp(level, 0, 1);
        return fraction > 0 ? Math.Min(width, Math.Max(width * fraction, minimum)) : 0;
    }
}
