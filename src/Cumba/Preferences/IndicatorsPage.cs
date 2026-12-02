using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Indicators page. Of its two "replace the system indicator" switches only the
/// volume one comes: brightness keys don't reach apps on Windows, so Windows' brightness
/// flyout shows beside the notch's.
/// </summary>
internal sealed class IndicatorsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    protected override ModelChange Watches => ModelChange.None;

    protected override void Build(StackPanel column)
    {
        var settings = Model.Settings;
        column.Children.Add(SettingsUi.Section(L("Volume and Brightness")));
        var levels = new List<UIElement>
        {
            SettingsUi.Card(L("Show volume changes in the notch"), VolumeToggle(settings.ShowsVolumeChanges)),
        };
        // As on the Mac, only while volume changes show. Brightness keys don't reach apps on
        // Windows, so there's no brightness counterpart.
        if (settings.ShowsVolumeChanges)
        {
            levels.Add(SettingsUi.Card(L("Replace the system volume indicator"), SettingsUi.Toggle(settings.ReplacesVolumeIndicator,
                on => Edit(() => Model.Update(s => s with { ReplacesVolumeIndicator = on }, ModelChange.Indicators))),
                L("Cumba handles the volume keys so only the notch shows the change.")));
        }
        levels.Add(SettingsUi.Card(L("Show brightness changes in the notch"), SettingsUi.Toggle(settings.ShowsBrightnessChanges,
            on => Edit(() => Model.Update(s => s with { ShowsBrightnessChanges = on }, ModelChange.Indicators)))));
        column.Children.Add(SettingsUi.Stack([.. levels]));

        column.Children.Add(SettingsUi.Section(L("Battery and Privacy")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Show a low battery in the notch"), SettingsUi.Toggle(settings.ShowsLowBattery,
                on => Edit(() => Model.Update(s => s with { ShowsLowBattery = on }, ModelChange.Indicators))),
                L("At 20% or less on battery, a red ring and the percentage stay beside the notch.")),
            SettingsUi.Card(L("Show when the microphone or camera is in use"), SettingsUi.Toggle(settings.ShowsPrivacyIndicators,
                on => Edit(() => Model.Update(s => s with { ShowsPrivacyIndicators = on }, ModelChange.Indicators))),
                L("win-indicators-privacy-dot"))));
    }

    /// <summary>Volume changes on or off; the page is built again to show or hide the replace switch under it.</summary>
    private ToggleSwitch VolumeToggle(bool isOn)
    {
        var toggle = SettingsUi.Toggle(isOn, on =>
        {
            Edit(() => Model.Update(s => s with { ShowsVolumeChanges = on }, ModelChange.Indicators));
            RebuildFocusing("indicators-volume");
        });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(toggle, "indicators-volume");
        return toggle;
    }
}
