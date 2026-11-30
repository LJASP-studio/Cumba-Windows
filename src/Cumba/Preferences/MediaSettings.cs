using Cumba.Core.Media;
using Cumba.Media;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>Media's settings: which kinds of players it shows.</summary>
internal static class MediaSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var help = SettingsUi.Secondary(c.L("win-media-help"));
        help.TextWrapping = TextWrapping.Wrap;
        help.Margin = new Thickness(1, 0, 0, 4);
        yield return help;
        foreach (var (source, title) in new[] { (MediaSource.Spotify, "Spotify"), (MediaSource.Browser, c.L("Browsers")), (MediaSource.OtherApp, c.L("Other Apps")) })
        {
            var key = MediaService.SourceKey(source);
            yield return SettingsUi.Card(title, SettingsUi.Toggle(!c.Model.Settings.DisabledMediaSources.Contains(key), on =>
                c.Edit(() => c.Model.Update(s => s with
                {
                    DisabledMediaSources = on
                        ? s.DisabledMediaSources.Where(k => k != key).ToList()
                        : s.DisabledMediaSources.Append(key).ToList(),
                }, ModelChange.Indicators))));
        }
    }
}
