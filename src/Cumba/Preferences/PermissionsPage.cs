using Cumba.Shell;
using Cumba.Widgets;
using Cumba.Widgets.Mirror;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Security.Authorization.AppCapabilityAccess;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Permissions page: what Cumba may use, each with its state now and one way to
/// change it. Nothing is asked at start; Windows' own prompt comes only from a click here or
/// in the feature's settings. Windows has no Automation or Accessibility permission for
/// what Cumba does, so those rows don't come.
/// </summary>
internal sealed class PermissionsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    protected override ModelChange Watches => ModelChange.Widgets;

    protected override void Build(StackPanel column)
    {
        var intro = SettingsUi.Secondary(L("win-permissions-intro"));
        intro.FontSize = 14;
        intro.Margin = new Thickness(1, 0, 0, 12);
        column.Children.Add(intro);
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Location"), LocationControl(), L("Weather widget: the weather where you are, rounded to about 10 km")),
            SettingsUi.Card(L("Camera"), CameraControl(), L("Mirror widget, only while the panel shows it")),
            AccountCards.Build(Model, [], null, RebuildFocusing)));
    }

    public override void OnShown()
    {
        // Access may have changed in Windows' Settings meanwhile.
        Rebuild();
    }

    private UIElement LocationControl()
    {
        switch (WeatherLocation.Access(Model))
        {
            case LocationAccess.Allowed:
                return Granted();
            case LocationAccess.Denied:
                return OpenSettings(WeatherLocation.OpenPrivacySettings);
            default:
                var allow = new Button { Content = L("Allow…") };
                AutomationProperties.SetAutomationId(allow, "permissions-location");
                allow.Click += async (_, _) =>
                {
                    allow.IsEnabled = false;
                    await WeatherLocation.RequestAccessAsync(Model);
                    RebuildFocusing("permissions-location");
                };
                return allow;
        }
    }

    /// <summary>
    /// Windows asks desktop apps nothing about the camera: one privacy switch covers them all.
    /// Its state shows when Windows tells it, and after Mirror was refused.
    /// </summary>
    private UIElement CameraControl()
    {
        if (!MirrorWidget.WasDenied && CameraAllowed())
        {
            return Granted();
        }
        return OpenSettings(MirrorWidget.OpenPrivacySettings);
    }

    internal static bool CameraAllowed()
    {
        try
        {
            return AppCapability.Create("webcam").CheckAccess() == AppCapabilityAccessStatus.Allowed;
        }
        catch (Exception e)
        {
            Log.Write($"camera access check unavailable: {e.GetType().Name}");
            return false;
        }
    }

    /// <summary>The Mac's green "Allowed" with its check mark.</summary>
    private StackPanel Granted()
    {
        var green = (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = green });
        row.Children.Add(new TextBlock { Text = L("Allowed"), Foreground = green });
        return row;
    }

    private Button OpenSettings(Action open)
    {
        var button = new Button { Content = L("Open Privacy Settings") };
        button.Click += (_, _) => open();
        return button;
    }
}
