using Cumba.Widgets;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>A widget that keeps its own file on this PC: what it keeps and where, with a way to see the file.</summary>
internal static class LocalFileSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c, string helpKey, string path, string automationId)
    {
        var show = new Button { Content = c.L("win-show-in-explorer") };
        AutomationProperties.SetAutomationId(show, automationId);
        // Before the first save there's no file yet: the folder it will be in.
        show.Click += (_, _) => FileShell.Reveal(File.Exists(path) ? path : Path.GetDirectoryName(path)!);
        yield return SettingsUi.Card(Path.GetFileName(path), show, c.L(helpKey));
    }
}
