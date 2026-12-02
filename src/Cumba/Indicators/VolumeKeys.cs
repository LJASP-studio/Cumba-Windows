using System.Runtime.InteropServices;
using Cumba.Core.Indicators;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Indicators;

/// <summary>
/// The Mac's "Replace the system volume indicator": Cumba registers the volume up, down and
/// mute keys as hot keys (documented RegisterHotKey, no permission), so Windows doesn't get
/// them and shows no volume flyout; Cumba sets the volume itself and the notch shows it.
/// Only these three keys come to Cumba, never typing. When another app holds a key, none
/// is taken and the keys work as before. Runs on the UI thread, which owns the tray window.
/// </summary>
internal sealed class VolumeKeys(TrayIcon tray, VolumeMonitor volume)
{
    private const uint VkVolumeMute = 0xAD;
    private const uint VkVolumeDown = 0xAE;
    private const uint VkVolumeUp = 0xAF;
    private static readonly (int Id, uint Key, VolumeKey Volume)[] Keys =
    [
        (0x4355, VkVolumeUp, VolumeKey.Up),
        (0x4356, VkVolumeDown, VolumeKey.Down),
        (0x4357, VkVolumeMute, VolumeKey.Mute),
    ];

    private bool on;

    public bool IsOn => on;

    public void Start()
    {
        if (on)
        {
            return;
        }
        foreach (var (id, key, _) in Keys)
        {
            // No MOD_NOREPEAT: holding a key keeps stepping, as Windows' own handling does.
            if (!Native.RegisterHotKey(tray.Handle, id, 0, key))
            {
                Log.Write($"volume keys: key {key:X2} taken ({Marshal.GetLastWin32Error()}); left to Windows");
                Release();
                return;
            }
        }
        tray.HotKey += Pressed;
        on = true;
        Log.Write($"volume keys taken");
    }

    public void Stop()
    {
        if (!on)
        {
            return;
        }
        tray.HotKey -= Pressed;
        Release();
        on = false;
        Log.Write($"volume keys given back");
    }

    private void Release()
    {
        foreach (var (id, _, _) in Keys)
        {
            Native.UnregisterHotKey(tray.Handle, id);
        }
    }

    private void Pressed(int id)
    {
        foreach (var (keyId, _, key) in Keys)
        {
            if (keyId == id)
            {
                // Core Audio is called from a thread-pool (MTA) thread, as the monitor's.
                Task.Run(() => volume.Press(key));
                return;
            }
        }
    }
}
