using Cumba.Widgets;
using Cumba.Widgets.Mirror;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// Mirror's settings. Windows asks no app-by-app question for desktop apps: camera access is
/// one switch in its privacy settings, so this offers the way there, and says when the last
/// try was refused.
/// </summary>
internal static class MirrorSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var open = new Button { Content = c.L("Open Privacy Settings") };
        open.Click += (_, _) => MirrorWidget.OpenPrivacySettings();
        yield return SettingsUi.Card(c.L("Camera"), open, MirrorWidget.WasDenied ? c.L("win-mirror-denied") : null);
    }
}
