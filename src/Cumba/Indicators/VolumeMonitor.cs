using System.Runtime.InteropServices;
using Cumba.Core.Indicators;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Indicators;

/// <summary>
/// The default speaker's volume and mute, from Windows' own change notification; follows the
/// default speaker when it changes and, as the Mac, reports the new speaker's level then.
/// Lives on a thread-pool (MTA) thread, and <see cref="Changed"/> comes on Windows' audio
/// thread or a thread-pool thread.
/// </summary>
internal sealed class VolumeMonitor : IMMNotificationClient, IAudioEndpointVolumeCallback
{
    private readonly object gate = new();
    private IMMDeviceEnumerator? enumerator;
    private IAudioEndpointVolume? endpoint;

    /// <summary>The volume (0 to 1) or mute changed.</summary>
    public event Action<double, bool>? Changed;

    public void Start()
    {
        lock (gate)
        {
            enumerator = (IMMDeviceEnumerator)new CoreAudio.MMDeviceEnumerator();
            enumerator.RegisterEndpointNotificationCallback(this);
            Attach();
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            Detach();
            enumerator?.UnregisterEndpointNotificationCallback(this);
            if (enumerator is not null)
            {
                Marshal.ReleaseComObject(enumerator);
            }
            enumerator = null;
        }
    }

    private void Attach()
    {
        Detach();
        if (enumerator is null || enumerator.GetDefaultAudioEndpoint(CoreAudio.Render, CoreAudio.ConsoleRole, out var device) != 0)
        {
            Log.Write($"volume: no speaker");
            return;
        }
        var id = CoreAudio.EndpointVolumeId;
        if (device.Activate(ref id, CoreAudio.ClsctxAll, IntPtr.Zero, out var volume) == 0 && volume is IAudioEndpointVolume ev)
        {
            endpoint = ev;
            endpoint.RegisterControlChangeNotify(this);
        }
        Marshal.ReleaseComObject(device);
    }

    private void Detach()
    {
        if (endpoint is null)
        {
            return;
        }
        endpoint.UnregisterControlChangeNotify(this);
        Marshal.ReleaseComObject(endpoint);
        endpoint = null;
    }

    /// <summary>
    /// A volume key Cumba took: up or down by Windows' own 2 % step (up also unmutes, as
    /// Windows does), or mute on and off. Windows then reports the change as any other.
    /// </summary>
    public void Press(VolumeKey key)
    {
        lock (gate)
        {
            if (endpoint is null)
            {
                return;
            }
            var context = Guid.Empty;
            if (endpoint.GetMute(out var muted) != 0 || endpoint.GetMasterVolumeLevelScalar(out var level) != 0)
            {
                return;
            }
            if (key == VolumeKey.Mute)
            {
                endpoint.SetMute(!muted, ref context);
                return;
            }
            if (key == VolumeKey.Up && muted)
            {
                endpoint.SetMute(false, ref context);
            }
            endpoint.SetMasterVolumeLevelScalar((float)VolumeSteps.Next(level, up: key == VolumeKey.Up), ref context);
        }
    }

    int IAudioEndpointVolumeCallback.OnNotify(IntPtr data)
    {
        if (data != IntPtr.Zero)
        {
            var notification = Marshal.PtrToStructure<CoreAudio.VolumeNotification>(data);
            Changed?.Invoke(notification.MasterVolume, notification.Muted != 0);
        }
        return 0;
    }

    void IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string? id)
    {
        if (flow == CoreAudio.Render && role == CoreAudio.ConsoleRole)
        {
            // Not inside Windows' callback: it mustn't wait on anything.
            Task.Run(() =>
            {
                lock (gate)
                {
                    Attach();
                    if (endpoint is not null
                        && endpoint.GetMasterVolumeLevelScalar(out var level) == 0
                        && endpoint.GetMute(out var muted) == 0)
                    {
                        Changed?.Invoke(level, muted);
                    }
                }
            });
        }
    }

    void IMMNotificationClient.OnDeviceStateChanged(string id, int state)
    {
    }

    void IMMNotificationClient.OnDeviceAdded(string id)
    {
    }

    void IMMNotificationClient.OnDeviceRemoved(string id)
    {
    }

    void IMMNotificationClient.OnPropertyValueChanged(string id, CoreAudio.PropertyKey key)
    {
    }
}
