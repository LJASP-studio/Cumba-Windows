using Cumba.Widgets;
using Cumba.Widgets.Todos;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>Settings > To-dos: where the to-dos are kept, and the file itself in File Explorer.</summary>
internal static class TodosSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c) =>
        LocalFileSettings.Build(c, "win-todos-help", TodoFeed.FilePath, "todos-file");
}
