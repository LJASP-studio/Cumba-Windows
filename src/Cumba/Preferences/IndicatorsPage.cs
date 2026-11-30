using Cumba.Shell;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Indicators page without its "replace the system indicator" switches: Windows has
/// no documented way to hide its own volume and brightness flyout, so both show.
/// </summary>
internal sealed class IndicatorsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    protected override ModelChange Watches => ModelChange.None;

    protected override void Build(StackPanel column)
    {
        var settings = Model.Settings;
        column.Children.Add(SettingsUi.Section(L("Volume and Brightness")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Show volume changes in the notch"), SettingsUi.Toggle(settings.ShowsVolumeChanges,
                on => Edit(() => Model.Update(s => s with { ShowsVolumeChanges = on }, ModelChange.Indicators)))),
            SettingsUi.Card(L("Show brightness changes in the notch"), SettingsUi.Toggle(settings.ShowsBrightnessChanges,
                on => Edit(() => Model.Update(s => s with { ShowsBrightnessChanges = on }, ModelChange.Indicators))))));

        column.Children.Add(SettingsUi.Section(L("Battery and Privacy")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Show a low battery in the notch"), SettingsUi.Toggle(settings.ShowsLowBattery,
                on => Edit(() => Model.Update(s => s with { ShowsLowBattery = on }, ModelChange.Indicators))),
                L("At 20% or less on battery, a red ring and the percentage stay beside the notch.")),
            SettingsUi.Card(L("Show when the microphone or camera is in use"), SettingsUi.Toggle(settings.ShowsPrivacyIndicators,
                on => Edit(() => Model.Update(s => s with { ShowsPrivacyIndicators = on }, ModelChange.Indicators))))));
    }
}
