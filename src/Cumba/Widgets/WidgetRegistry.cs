using Cumba.Preferences;
using Cumba.Shell;
using Cumba.Widgets.ClipHistory;
using Cumba.Widgets.Mirror;
using Cumba.Widgets.Shortcuts;
using Cumba.Widgets.Teleprompter;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml;
using Color = Windows.UI.Color;

namespace Cumba.Widgets;

/// <summary>What a widget's settings section gets: the model, strings and the page's edit helpers.</summary>
/// <param name="Edit">Runs a change without rebuilding the page under the control being used.</param>
/// <param name="Rebuild">Builds the page again, keeping focus on the control with this automation id.</param>
internal sealed record WidgetSettingsContext(AppModel Model, Func<string, string> L, Action<Action> Edit, Action<string> Rebuild);

/// <summary>
/// A widget kind as the app shows it: name and summary (string keys), symbol (a SymbolMap
/// name) and color in the gallery, how to build its view, and its section on the Widgets
/// settings page, if it has settings.
/// </summary>
internal sealed record WidgetInfo(
    string Kind,
    string TitleKey,
    string SummaryKey,
    string Symbol,
    Color Color,
    Func<WidgetContext, PanelWidget> Create,
    Func<WidgetSettingsContext, IEnumerable<UIElement>>? Settings = null);

/// <summary>Every widget kind's <see cref="WidgetInfo"/>; the order matches WidgetCatalog.All.</summary>
internal static class WidgetRegistry
{
    public static IReadOnlyList<WidgetInfo> All { get; } =
    [
        MediaWidget.Info,
        Agents.AgentsWidget.Info,
        CalendarWidget.Info,
        TimerWidget.Info,
        BatteryWidget.Info,
        TrayWidget.Info,
        MirrorWidget.Info,
        WeatherWidget.Info,
        ShortcutsWidget.Info,
        SystemStatsWidget.Info,
        KeepAwakeWidget.Info,
        PomodoroWidget.Info,
        Notes.NotesWidget.Info,
        Todos.TodosWidget.Info,
        ClipboardWidget.Info,
        TeleprompterWidget.Info,
        LyricsWidget.Info,
    ];

    public static WidgetInfo? Find(string kind) => All.FirstOrDefault(i => i.Kind == kind);

    public static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(255, r, g, b);
}
