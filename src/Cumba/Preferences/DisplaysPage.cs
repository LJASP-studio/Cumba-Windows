using Cumba.Core.Notch;
using Cumba.Shell;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Displays page: the display the panel is on (the laptop's own, the main one or
/// the one with the pointer) and hiding in full screen apps.
/// </summary>
internal sealed class DisplaysPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    private static readonly PanelScreen[] Choices = [PanelScreen.BuiltIn, PanelScreen.Main, PanelScreen.Pointer];

    protected override ModelChange Watches => ModelChange.Behavior;

    protected override void Build(StackPanel column)
    {
        var settings = Model.Settings;
        var choice = PanelScreens.Parse(settings.GetText(PanelScreens.Key));
        var display = SettingsUi.Combo(
            [L("win-display-builtin"), L("The main display"), L("The display with the pointer")],
            Array.IndexOf(Choices, choice),
            index => Edit(() => Model.Update(
                s => s.WithValue(PanelScreens.Key, PanelScreens.RawValue(Choices[index])), ModelChange.Behavior)));
        column.Children.Add(SettingsUi.Section(L("Show the Panel On")));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Display"), display, L("win-displays-fallback"))));

        column.Children.Add(SettingsUi.Section(L("Full Screen")));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Hide in full screen apps"), SettingsUi.Toggle(
            settings.HidesInFullScreen,
            on => Edit(() => Model.Update(s => s with { HidesInFullScreen = on }, ModelChange.Behavior))),
            L("The notch steps aside while a video or an app fills the screen."))));
    }
}
