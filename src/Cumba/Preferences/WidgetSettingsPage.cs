using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// One widget's own settings on a page of their own, as on the Mac; while the widget isn't in
/// the panel, the Mac's line saying to add it.
/// </summary>
internal sealed class WidgetSettingsPage(AppModel model, PageInfo info, WidgetInfo widget) : SettingsPage(model, info)
{
    public WidgetInfo Widget { get; } = widget;

    protected override ModelChange Watches => ModelChange.Tabs;

    /// <summary>The page's name, line and symbol: the widget's, as in the gallery.</summary>
    public static PageInfo Describe(WidgetInfo widget, Localizer strings) => new(
        "widget." + widget.Kind, SymbolMap.Glyph(widget.Symbol, filled: true), widget.Color,
        strings[widget.TitleKey], strings[widget.SummaryKey]);

    protected override void Build(StackPanel column)
    {
        var placed = Model.Layout.Tabs.Any(t => t.Widgets.Contains(Widget.Kind));
        var cards = placed && Widget.Settings is { } settings
            ? settings(new WidgetSettingsContext(Model, L, Edit, RebuildFocusing)).ToList()
            : [];
        if (cards.Count == 0)
        {
            column.Children.Add(SettingsUi.Secondary(L("Add this widget to the panel to change its settings.")));
            return;
        }
        column.Children.Add(SettingsUi.Stack([.. cards]));
    }
}
