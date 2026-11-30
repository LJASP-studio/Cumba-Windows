using Cumba.Widgets;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>Settings > Widgets > Lyrics: nothing to set, only what goes out and where.</summary>
internal static class LyricsSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var note = SettingsUi.Secondary(c.L("win-lyrics-privacy"));
        note.Margin = new Thickness(1, 0, 0, 0);
        yield return note;
    }
}
