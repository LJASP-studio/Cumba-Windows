using Cumba.Shell;
using Windows.Devices.Enumeration;

namespace Cumba.Widgets.Mirror;

/// <summary>
/// Whether Windows lets Cumba use the camera, read from its privacy settings by the
/// documented DeviceAccessInformation (for a desktop app: camera access and "Let desktop apps
/// access your camera"), as the Mac's settings show the camera permission.
/// </summary>
internal static class CameraAccess
{
    private static DeviceAccessInformation? information;

    /// <summary>The setting changed; on Windows' thread.</summary>
    public static event Action? Changed;

    public static DeviceAccessStatus Status
    {
        get
        {
            try
            {
                if (information is null)
                {
                    information = DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture);
                    information.AccessChanged += (_, _) => Changed?.Invoke();
                }
                return information.CurrentStatus;
            }
            catch (Exception e)
            {
                Log.Write($"camera access unknown: {e.GetType().Name}");
                return DeviceAccessStatus.Unspecified;
            }
        }
    }
}
