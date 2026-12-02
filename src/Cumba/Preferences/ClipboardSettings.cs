using Cumba.Core.Clipboard;
using Cumba.Shell;
using Cumba.Widgets;
using Cumba.Widgets.ClipHistory;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Preferences;

/// <summary>
/// Clipboard History's settings, as on the Mac: what it keeps, new screenshots on or off
/// (with where they come from, and a note when that folder can't be read), and Clear History.
/// </summary>
internal static class ClipboardSettings
{
    private const string ScreenshotsId = "clipboard-screenshots";
    private const string ClearId = "clipboard-clear";

    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var service = ClipboardService.Current;
        var help = SettingsUi.Secondary(c.Model.Strings.Format("win-clipboard-help", ClipboardHistory.MaxEntries));
        help.Margin = new Thickness(1, 0, 0, 4);
        yield return help;

        var includes = c.Model.Settings.GetFlag(ClipboardService.ScreenshotsKey, false);
        var folder = service?.ScreenshotsFolderName ?? "Screenshots";
        var toggle = SettingsUi.Toggle(includes, on =>
        {
            c.Edit(() => c.Model.Update(s => s.WithValue(ClipboardService.ScreenshotsKey, on), ModelChange.Widgets));
            _ = ShowOutcomeAsync(c);
        });
        AutomationProperties.SetAutomationId(toggle, ScreenshotsId);
        yield return SettingsUi.Card(c.L("Add new screenshots"), toggle, c.Model.Strings.Format("win-clipboard-screenshots-help", folder));

        if (includes && service?.ScreenshotsUnavailable == true)
        {
            var warning = SettingsUi.Secondary(c.L("win-clipboard-screenshots-unavailable"));
            warning.Foreground = new SolidColorBrush(Widgets.Tray.WidgetParts.Orange);
            warning.Margin = new Thickness(1, 0, 0, 0);
            yield return warning;
        }

        // Red, as the Mac's destructive button.
        var clear = new Button { Content = c.L("Clear History"), IsEnabled = service?.Items.Count > 0, Margin = new Thickness(0, 4, 0, 0) };
        clear.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        AutomationProperties.SetAutomationId(clear, ClearId);
        clear.Click += (_, _) =>
        {
            service?.Clear();
            c.Rebuild(ClearId);
        };
        yield return clear;
    }

    /// <summary>Once the folder has been tried, the page shows whether it can be read.</summary>
    private static async Task ShowOutcomeAsync(WidgetSettingsContext c)
    {
        try
        {
            if (ClipboardService.Current is { } service)
            {
                await service.ScreenshotsApplied;
            }
            c.Rebuild(ScreenshotsId);
        }
        catch (Exception e)
        {
            Log.Write($"clipboard settings update failed: {e.GetType().Name}");
        }
    }
}
