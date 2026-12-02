using Cumba.Core.Indicators;
using Cumba.Core.Live;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Indicators;

/// <summary>
/// The system indicators beside the notch, each on only while its setting is (the Mac's
/// rules): volume and brightness changes for 1.5 seconds, a low battery until it's plugged
/// in, and a dot while a microphone or camera is in use. A switched-off indicator's listener
/// doesn't run.
/// </summary>
internal sealed class SystemIndicators
{
    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly VolumeMonitor volume = new();
    private readonly BrightnessMonitor brightness = new();
    private readonly BatteryMonitor battery = new();
    private readonly PrivacyMonitor privacy = new();
    private readonly LevelPeek volumePeek;
    private readonly LevelPeek brightnessPeek;
    private readonly BrightnessFilter brightnessFilter = new();
    private readonly LowBatteryPeek batteryPeek;
    private readonly PrivacyPeek privacyPeek;
    private readonly VolumeKeys volumeKeys;
    /// <summary>The Mac's 1.5 seconds; longer with --hold-levels, for screenshots.</summary>
    private static readonly TimeSpan LevelDuration = LaunchOptions.Current.HoldsLevels ? TimeSpan.FromSeconds(8) : IndicatorMath.LevelDuration;

    private (double Volume, bool Muted)? lastVolume;
    private bool volumeOn;
    private bool brightnessOn;
    private bool batteryOn;
    private bool privacyOn;

    public SystemIndicators(DispatcherQueue queue, AppModel model, LiveActivities live, TrayIcon tray)
    {
        volumeKeys = new VolumeKeys(tray, volume);
        this.queue = queue;
        this.model = model;
        this.live = live;
        var strings = model.Strings;
        var culture = strings.Culture;
        volumePeek = new LevelPeek(culture);
        brightnessPeek = new LevelPeek(culture);
        batteryPeek = new LowBatteryPeek(culture, strings["Low battery"]);
        privacyPeek = new PrivacyPeek(strings["Camera in use"], strings["Microphone in use"]);
        volume.Changed += (level, muted) => queue.Post("volume", () => VolumeChanged(level, muted));
        brightness.Changed += level => queue.Post("brightness", () => BrightnessChanged(level));
        battery.Changed += status => queue.Post("battery", () => BatteryChanged(status));
        privacy.Changed += state => queue.Post("privacy", () => PrivacyChanged(state));
    }

    public void Start()
    {
        Apply();
        model.Changed += _ => Apply();
    }

    /// <summary>Starts and stops the listeners to match the settings.</summary>
    private void Apply()
    {
        var settings = model.Settings;
        if (settings.ShowsVolumeChanges != volumeOn)
        {
            volumeOn = settings.ShowsVolumeChanges;
            lastVolume = null;
            // Core Audio wants a thread-pool (MTA) thread, not the UI's.
            Background(volumeOn ? volume.Start : volume.Stop, "volume");
            if (!volumeOn)
            {
                live.Dismiss(IndicatorMath.VolumeId);
            }
        }
        // As the Mac: the keys are taken only while volume changes show.
        if (settings.ShowsVolumeChanges && settings.ReplacesVolumeIndicator)
        {
            volumeKeys.Start();
        }
        else
        {
            volumeKeys.Stop();
        }
        if (settings.ShowsBrightnessChanges != brightnessOn)
        {
            brightnessOn = settings.ShowsBrightnessChanges;
            brightnessFilter.Reset();
            Background(brightnessOn ? brightness.Start : brightness.Stop, "brightness");
            if (!brightnessOn)
            {
                live.Dismiss(IndicatorMath.BrightnessId);
            }
        }
        if (settings.ShowsLowBattery != batteryOn)
        {
            batteryOn = settings.ShowsLowBattery;
            if (batteryOn)
            {
                battery.Start();
                BatteryChanged(battery.Status);
            }
            else
            {
                battery.Stop();
                live.Dismiss(IndicatorMath.LowBatteryId);
            }
        }
        if (settings.ShowsPrivacyIndicators != privacyOn)
        {
            privacyOn = settings.ShowsPrivacyIndicators;
            if (LaunchOptions.Current.FakePrivacy)
            {
                PrivacyChanged(new PrivacyState(Microphone: true, Camera: true));
            }
            else
            {
                Background(privacyOn ? privacy.Start : privacy.Stop, "privacy");
            }
            if (!privacyOn)
            {
                live.Dismiss(IndicatorMath.PrivacyId);
            }
        }
    }

    private static void Background(Action action, string what) => Task.Run(() =>
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Write($"{what} indicator failed: {e.GetType().Name} {e.Message}");
        }
    });

    private void VolumeChanged(double level, bool muted)
    {
        var key = (Math.Round(level, 3), muted);
        if (!volumeOn || key == lastVolume)
        {
            return;
        }
        lastVolume = key;
        var shown = IndicatorMath.ShownVolume(level, muted);
        volumePeek.Set(IndicatorMath.Speaker(shown), shown, model.Strings["Volume"]);
        live.Show(IndicatorMath.VolumeId, LivePriority.Volume, volumePeek, LevelDuration);
    }

    private void BrightnessChanged(double level)
    {
        if (!brightnessOn || !brightnessFilter.Shows(level))
        {
            return;
        }
        brightnessPeek.Set(IndicatorMath.Sun(level), level, model.Strings["Brightness"]);
        live.Show(IndicatorMath.BrightnessId, LivePriority.Volume, brightnessPeek, LevelDuration);
    }

    private void BatteryChanged(BatteryStatus? status)
    {
        if (!batteryOn || status is not { IsLow: true })
        {
            live.Dismiss(IndicatorMath.LowBatteryId);
            return;
        }
        batteryPeek.Set(status.Percent);
        live.Show(IndicatorMath.LowBatteryId, LivePriority.LowBattery, batteryPeek);
    }

    private void PrivacyChanged(PrivacyState state)
    {
        if (!privacyOn || !state.Any)
        {
            live.Dismiss(IndicatorMath.PrivacyId);
            return;
        }
        privacyPeek.Set(state);
        live.Show(IndicatorMath.PrivacyId, LivePriority.Privacy, privacyPeek);
    }
}
