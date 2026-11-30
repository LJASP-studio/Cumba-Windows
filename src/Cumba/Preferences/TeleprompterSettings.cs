using Cumba.Core.Teleprompter;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>The Teleprompter's settings, as on the Mac: the script, its speed and size, and leaving the panel out of screen sharing.</summary>
internal static class TeleprompterSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var settings = c.Model.Settings;
        var culture = c.Model.Strings.Culture;

        var script = new TextBox
        {
            Text = settings.GetText(TeleprompterOptions.TextKey) ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
            MaxHeight = 360,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(script, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(script, c.L("Script"));
        script.TextChanged += (_, _) =>
        {
            var value = script.Text;
            c.Edit(() => c.Model.Update(s => s.WithValue(TeleprompterOptions.TextKey, value.Length == 0 ? null : value), ModelChange.Widgets));
        };
        var column = new StackPanel { Spacing = 8 };
        column.Children.Add(new TextBlock { Text = c.L("Script") });
        column.Children.Add(script);
        yield return SettingsUi.Box(column);

        yield return SettingsUi.Card(c.L("Speed"), SettingsUi.Slider(
            TeleprompterOptions.SpeedRange.Min, TeleprompterOptions.SpeedRange.Max, 1,
            TeleprompterOptions.Clamp(settings.GetNumber(TeleprompterOptions.SpeedKey, TeleprompterOptions.DefaultSpeed), TeleprompterOptions.SpeedRange),
            v => SettingsUi.Number(v, 0, culture),
            v => c.Edit(() => c.Model.Update(s => s.WithValue(TeleprompterOptions.SpeedKey, Math.Round(v)), ModelChange.Widgets))));

        yield return SettingsUi.Card(c.L("Text Size"), SettingsUi.Slider(
            TeleprompterOptions.FontSizeRange.Min, TeleprompterOptions.FontSizeRange.Max, 1,
            TeleprompterOptions.Clamp(settings.GetNumber(TeleprompterOptions.FontSizeKey, TeleprompterOptions.DefaultFontSize), TeleprompterOptions.FontSizeRange),
            v => SettingsUi.Number(v, 0, culture),
            v => c.Edit(() => c.Model.Update(s => s.WithValue(TeleprompterOptions.FontSizeKey, Math.Round(v)), ModelChange.Widgets))));

        yield return SettingsUi.Card(c.L("win-teleprompter-hide-capture"), SettingsUi.Toggle(
            settings.GetFlag(TeleprompterOptions.HidesFromCaptureKey, TeleprompterOptions.DefaultHidesFromCapture),
            on => c.Edit(() => c.Model.Update(s => s.WithValue(TeleprompterOptions.HidesFromCaptureKey, on), ModelChange.Widgets))));
    }
}
