using Cumba.Widgets;
using Cumba.Widgets.Notes;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>
/// Settings > Notes: the Microsoft account, where the sign-in can't hide behind the panel,
/// and what Cumba does with your OneNote pages.
/// </summary>
internal static class NotesSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        if (NotesFeed.Shared is not { } feed)
        {
            yield break;
        }
        yield return AccountCards.Build(c.Model, [Account.GraphApp.Scopes.NotesRead, Account.GraphApp.Scopes.NotesCreate], feed.Reload, c.Rebuild);
        var help = SettingsUi.Secondary(c.L("win-notes-help"));
        help.Margin = new Thickness(1, 4, 0, 0);
        yield return help;
        yield return AccountCards.Privacy(c.Model);
    }
}
