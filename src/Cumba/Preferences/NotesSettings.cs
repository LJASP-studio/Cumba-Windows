using Cumba.Widgets;
using Cumba.Widgets.Notes;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>Settings > Notes: where the notes are kept, and the file itself in File Explorer.</summary>
internal static class NotesSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c) =>
        LocalFileSettings.Build(c, "win-notes-help", NotesFeed.FilePath, "notes-file");
}
