# The default speaker in the VM through Core Audio: mute, volume and the peak meter.
# audio.ps1 state | mute | unmute | volume <0..1> | peak <seconds>
# "peak" samples the meter every 50 ms and prints the highest value; anything above 0 means
# sound reached the speaker, and the caller stops the test.
param([string] $Action = 'state', [double] $Value = 0)
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Speaker {
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }
    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume {
        int RegisterControlChangeNotify(IntPtr n); int UnregisterControlChangeNotify(IntPtr n);
        int GetChannelCount(out uint c);
        int SetMasterVolumeLevel(float db, ref Guid ctx); int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        int GetMasterVolumeLevel(out float db); int GetMasterVolumeLevelScalar(out float v);
        int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx); int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float db); int GetChannelVolumeLevelScalar(uint ch, out float v);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { int GetPeakValue(out float peak); }

    static object Activate(Guid iid) {
        var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice d; Marshal.ThrowExceptionForHR(e.GetDefaultAudioEndpoint(0, 1, out d));
        object o; Marshal.ThrowExceptionForHR(d.Activate(ref iid, 23, IntPtr.Zero, out o));
        return o;
    }
    static IAudioEndpointVolume Volume() { return (IAudioEndpointVolume)Activate(new Guid("5CDF2C82-841E-4546-9722-0CF74078229A")); }
    public static string State() { float v; bool m; var a = Volume(); a.GetMasterVolumeLevelScalar(out v); a.GetMute(out m); return "volume=" + v.ToString("F2") + " muted=" + m; }
    public static void Mute(bool mute) { var g = Guid.Empty; Volume().SetMute(mute, ref g); }
    public static void SetVolume(float v) { var g = Guid.Empty; Volume().SetMasterVolumeLevelScalar(v, ref g); }
    public static float Peak(int ms) {
        var meter = (IAudioMeterInformation)Activate(new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"));
        float max = 0;
        for (var t = 0; t < ms; t += 50) { float p; meter.GetPeakValue(out p); if (p > max) max = p; System.Threading.Thread.Sleep(50); }
        return max;
    }
}
'@
switch ($Action) {
  'mute'   { [Speaker]::Mute($true) }
  'unmute' { [Speaker]::Mute($false) }
  'volume' { [Speaker]::SetVolume([float]$Value) }
  'peak'   { 'peak={0:F6}' -f [Speaker]::Peak([int]($Value * 1000)); return }
}
[Speaker]::State()
