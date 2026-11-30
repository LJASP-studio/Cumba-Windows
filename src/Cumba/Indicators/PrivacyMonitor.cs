using System.Runtime.InteropServices;
using Cumba.Core.Indicators;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Indicators;

/// <summary>
/// Whether a microphone or a camera is in use, from Windows' notifications: active capture
/// sessions on every microphone (Core Audio) and processes streaming from a camera (Media
/// Foundation's sensor activity monitor). Only "in use" is read, never sound or picture.
/// <see cref="Changed"/> comes on Windows' threads.
/// </summary>
internal sealed class PrivacyMonitor : IMMNotificationClient, IAudioSessionNotification, IMFSensorActivitiesReportCallback
{
    private readonly object gate = new();
    private readonly List<IAudioSessionManager2> managers = [];
    private readonly List<(IAudioSessionControl Session, SessionEvents Events)> sessions = [];
    private IMMDeviceEnumerator? enumerator;
    private IMFSensorActivityMonitor? cameras;
    private bool camera;
    private PrivacyState state;

    public event Action<PrivacyState>? Changed;

    public void Start()
    {
        lock (gate)
        {
            enumerator = (IMMDeviceEnumerator)new CoreAudio.MMDeviceEnumerator();
            enumerator.RegisterEndpointNotificationCallback(this);
            WatchMicrophones();
        }
        try
        {
            MediaFoundation.MFStartup(MediaFoundation.Version, MediaFoundation.StartupLite);
            if (SensorActivity.MFCreateSensorActivityMonitor(this, out var monitor) == 0)
            {
                cameras = monitor;
                cameras.Start();
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            Log.Write($"camera activity unavailable: {e.GetType().Name}");
        }
        Report();
    }

    public void Stop()
    {
        cameras?.Stop();
        if (cameras is not null)
        {
            Marshal.ReleaseComObject(cameras);
        }
        cameras = null;
        lock (gate)
        {
            ForgetMicrophones();
            enumerator?.UnregisterEndpointNotificationCallback(this);
            if (enumerator is not null)
            {
                Marshal.ReleaseComObject(enumerator);
            }
            enumerator = null;
        }
    }

    /// <summary>Listens for capture sessions on every active microphone.</summary>
    private void WatchMicrophones()
    {
        ForgetMicrophones();
        if (enumerator is null || enumerator.EnumAudioEndpoints(CoreAudio.Capture, CoreAudio.DeviceStateActive, out var devices) != 0)
        {
            return;
        }
        devices.GetCount(out var count);
        for (uint i = 0; i < count; i++)
        {
            if (devices.Item(i, out var device) != 0)
            {
                continue;
            }
            var id = CoreAudio.SessionManager2Id;
            if (device.Activate(ref id, CoreAudio.ClsctxAll, IntPtr.Zero, out var result) == 0 && result is IAudioSessionManager2 manager)
            {
                managers.Add(manager);
                // Windows only starts reporting new sessions once the list was asked for.
                if (manager.GetSessionEnumerator(out var list) == 0)
                {
                    list.GetCount(out var n);
                    for (var s = 0; s < n; s++)
                    {
                        if (list.GetSession(s, out var session) == 0)
                        {
                            Track(session);
                        }
                    }
                    Marshal.ReleaseComObject(list);
                }
                manager.RegisterSessionNotification(this);
            }
            Marshal.ReleaseComObject(device);
        }
        Marshal.ReleaseComObject(devices);
    }

    private void ForgetMicrophones()
    {
        foreach (var (session, events) in sessions)
        {
            session.UnregisterAudioSessionNotification(events);
            Marshal.ReleaseComObject(session);
        }
        sessions.Clear();
        foreach (var manager in managers)
        {
            manager.UnregisterSessionNotification(this);
            Marshal.ReleaseComObject(manager);
        }
        managers.Clear();
    }

    private void Track(IAudioSessionControl session)
    {
        var events = new SessionEvents(this);
        session.RegisterAudioSessionNotification(events);
        sessions.Add((session, events));
    }

    /// <summary>Works out the state again and reports it when it changed.</summary>
    private void Report()
    {
        PrivacyState next;
        lock (gate)
        {
            var microphone = sessions.Any(s => s.Session.GetState(out var st) == 0 && st == CoreAudio.SessionStateActive);
            next = new PrivacyState(microphone, camera);
            if (next == state)
            {
                return;
            }
            state = next;
        }
        Changed?.Invoke(next);
    }

    int IAudioSessionNotification.OnSessionCreated(IAudioSessionControl session)
    {
        Task.Run(() =>
        {
            lock (gate)
            {
                Track(session);
            }
            Report();
        });
        return 0;
    }

    int IMFSensorActivitiesReportCallback.OnActivitiesReport(IMFSensorActivitiesReport report)
    {
        var streaming = false;
        if (report.GetCount(out var count) == 0)
        {
            for (uint i = 0; i < count && !streaming; i++)
            {
                if (report.GetActivityReport(i, out var device) != 0)
                {
                    continue;
                }
                device.GetProcessCount(out var processes);
                for (uint p = 0; p < processes && !streaming; p++)
                {
                    if (device.GetProcessActivity(p, out var activity) == 0)
                    {
                        streaming = activity.GetStreamingState(out var on) == 0 && on;
                        Marshal.ReleaseComObject(activity);
                    }
                }
                Marshal.ReleaseComObject(device);
            }
        }
        lock (gate)
        {
            camera = streaming;
        }
        Task.Run(Report);
        return 0;
    }

    void IMMNotificationClient.OnDeviceStateChanged(string id, int newState) => Rescan();

    void IMMNotificationClient.OnDeviceAdded(string id) => Rescan();

    void IMMNotificationClient.OnDeviceRemoved(string id) => Rescan();

    void IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string? id)
    {
    }

    void IMMNotificationClient.OnPropertyValueChanged(string id, CoreAudio.PropertyKey key)
    {
    }

    /// <summary>A microphone came or went; not inside Windows' callback, which mustn't wait.</summary>
    private void Rescan() => Task.Run(() =>
    {
        lock (gate)
        {
            if (enumerator is not null)
            {
                WatchMicrophones();
            }
        }
        Report();
    });

    /// <summary>One session's state changes, passed on as a fresh look at every session.</summary>
    private sealed class SessionEvents(PrivacyMonitor owner) : IAudioSessionEvents
    {
        public int OnDisplayNameChanged(string name, ref Guid context) => 0;
        public int OnIconPathChanged(string path, ref Guid context) => 0;
        public int OnSimpleVolumeChanged(float volume, int muted, ref Guid context) => 0;
        public int OnChannelVolumeChanged(uint count, IntPtr volumes, uint changed, ref Guid context) => 0;
        public int OnGroupingParamChanged(ref Guid grouping, ref Guid context) => 0;

        public int OnStateChanged(int newState)
        {
            Task.Run(owner.Report);
            return 0;
        }

        public int OnSessionDisconnected(int reason)
        {
            Task.Run(owner.Report);
            return 0;
        }
    }
}

/// <summary>Media Foundation start-up, for the sensor activity monitor.</summary>
internal static class MediaFoundation
{
    public const uint Version = 0x00020070;
    public const uint StartupLite = 1;

    [DllImport("mfplat.dll", ExactSpelling = true)]
    public static extern int MFStartup(uint version, uint flags);
}
