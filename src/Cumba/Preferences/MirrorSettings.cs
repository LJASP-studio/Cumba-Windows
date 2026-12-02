using Cumba.Widgets;
using Cumba.Widgets.Mirror;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Devices.Enumeration;

namespace Cumba.Preferences;

/// <summary>
/// Mirror's settings, the Mac's camera permission row: "Camera access granted" when Windows
/// allows it; otherwise the way to Windows' privacy settings (desktop apps get no app-by-app
/// question there), and a note when access is off. It follows the setting while open.
/// </summary>
internal static class MirrorSettings
{
    private const string CameraId = "mirror-camera";
    private static Action? refresh;
    private static bool watching;

    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        Watch(c);
        var status = CameraAccess.Status;
        if (status == DeviceAccessStatus.Allowed)
        {
            // Green, check mark and words alike, as the Mac's label.
            var green = (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"];
            var granted = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            granted.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = green });
            granted.Children.Add(new TextBlock { Text = c.L("Camera access granted"), Foreground = green, VerticalAlignment = VerticalAlignment.Center });
            AutomationProperties.SetAutomationId(granted, CameraId);
            yield return SettingsUi.Card(c.L("Camera"), granted);
            yield break;
        }
        var denied = status is DeviceAccessStatus.DeniedByUser or DeviceAccessStatus.DeniedBySystem || MirrorWidget.WasDenied;
        var open = new Button { Content = c.L("Open Privacy Settings") };
        AutomationProperties.SetAutomationId(open, CameraId);
        open.Click += (_, _) => MirrorWidget.OpenPrivacySettings();
        yield return SettingsUi.Card(c.L("Camera"), open, denied ? c.L("win-mirror-denied") : null);
    }

    /// <summary>One listener for the page, however often it's rebuilt; it rebuilds the page when the setting changes.</summary>
    private static void Watch(WidgetSettingsContext c)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        refresh = () => queue?.TryEnqueue(() => c.Rebuild(CameraId));
        if (!watching)
        {
            watching = true;
            CameraAccess.Changed += () => refresh?.Invoke();
        }
    }
}
