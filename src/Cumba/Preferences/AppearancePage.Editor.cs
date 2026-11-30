using Cumba.Core.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>The theme editor's sections, as on the Mac (ThemeEditorSections).</summary>
internal sealed partial class AppearancePage
{
    /// <summary>Applies an edit to the selected theme; the panel and its card show it at once.</summary>
    private void Change(Func<Theme, Theme> edit)
    {
        Edit(() => Model.EditTheme(edit(Model.Theme)));
        CurrentCard?.Picture.Redraw();
        if (restoreButton is not null)
        {
            restoreButton.IsEnabled = Model.Themes.IsChanged(Model.Theme.Id);
        }
    }

    private Border ColorCard(string title, HexColor color, Func<Theme, HexColor, Theme> edit, out ColorButton button, string? description = null)
    {
        button = SettingsUi.ColorButton(color, value => Change(t => edit(t, value)));
        return SettingsUi.Card(title, button, description);
    }

    private void BuildEditor(StackPanel column)
    {
        var theme = Model.Theme;
        var culture = Model.Strings.Culture;
        string Whole(double value) => SettingsUi.Number(value, 0, culture);
        string Two(double value) => SettingsUi.Number(value, 2, culture);

        // Material: the cards that don't apply to it are hidden, not rebuilt, so focus stays.
        var tint = ColorCard(L("Tint"), theme.Tint, (t, c) => t with { Tint = c }, out _);
        var background = ColorCard(L("Background"), theme.Background, (t, c) => t with { Background = c }, out _);
        var bottom = ColorCard(L("Bottom color"), theme.Gradient ?? theme.Background, (t, c) => t with { Gradient = c }, out var bottomButton);
        Border gradient = null!;
        gradient = SettingsUi.Card(L("Gradient"), SettingsUi.Toggle(theme.Gradient is not null, on =>
        {
            // A first bottom color: the background with a hint of the accent.
            var start = Model.Theme.Background.Mix(Model.Theme.Accent, 0.3);
            Change(t => t with { Gradient = on ? start : null });
            bottomButton.Set(on ? start : Model.Theme.Background);
            ShowMaterial();
        }));
        void ShowMaterial()
        {
            var material = Model.Theme.Material;
            tint.Visibility = material == ThemeMaterial.Tinted ? Visibility.Visible : Visibility.Collapsed;
            background.Visibility = gradient.Visibility = material == ThemeMaterial.Solid ? Visibility.Visible : Visibility.Collapsed;
            bottom.Visibility = material == ThemeMaterial.Solid && Model.Theme.Gradient is not null ? Visibility.Visible : Visibility.Collapsed;
        }
        var material = SettingsUi.Combo([L("Glass"), L("Solid black"), L("Tinted glass")], (int)theme.Material, index =>
        {
            Change(t => t with { Material = (ThemeMaterial)index });
            ShowMaterial();
        });
        ShowMaterial();
        column.Children.Add(SettingsUi.Section(L("Material")));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Material"), material), tint, background, gradient, bottom));

        // Colors.
        var edge = ColorCard(L("Edge color"), theme.Glow ?? theme.Background, (t, c) => t with { Glow = c }, out var edgeButton,
            L("The edge fades from this color into the accent."));
        edge.Visibility = theme.Glow is null ? Visibility.Collapsed : Visibility.Visible;
        var neon = SettingsUi.Card(L("Neon edge"), SettingsUi.Toggle(theme.Glow is not null, on =>
        {
            var start = Model.Theme.Accent;
            Change(t => t with { Glow = on ? start : null });
            edgeButton.Set(on ? start : Model.Theme.Background);
            edge.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }));
        var palms = SettingsUi.Card(L("Palm trees"), SettingsUi.Toggle(theme.Scenery == Scenery.Palms,
            on => Change(t => t with { Scenery = on ? Scenery.Palms : null })),
            L("Faint palm silhouettes in the bottom corners of the open panel."));
        var indicatorCombo = SettingsUi.Combo(
            [L("Theme colors"), L("White"), L("Blue"), L("Green"), L("Orange"), L("Pink"), L("Purple")], (int)theme.IndicatorColor,
            index => Change(t => t with { IndicatorColor = (IndicatorColor)index }));
        // While the list is open, the notch shows a sample level in the color under the pointer.
        indicatorCombo.DropDownOpened += (_, _) => Model.SetPreview(Shell.PanelPreview.Peek);
        indicatorCombo.DropDownClosed += (_, _) => Model.SetPreview(Shell.PanelPreview.Open);
        var indicator = SettingsUi.Card(L("Volume and brightness"), indicatorCombo,
            L("Color of the volume and brightness levels beside the notch."));
        var font = SettingsUi.Card(L("Font"), SettingsUi.Combo(
            [L("Default"), L("Rounded"), L("Monospaced"), L("Serif")], (int)theme.FontDesign,
            index => Change(t => t with { FontDesign = (ThemeFontDesign)index })));
        column.Children.Add(SettingsUi.Section(L("Colors")));
        column.Children.Add(SettingsUi.Stack(
            ColorCard(L("Text"), theme.Foreground, (t, c) => t with { Foreground = c }, out _),
            ColorCard(L("Secondary text"), theme.Secondary, (t, c) => t with { Secondary = c }, out _),
            ColorCard(L("Accent"), theme.Accent, (t, c) => t with { Accent = c }, out _),
            neon, edge, palms, indicator, font));

        // Shape.
        column.Children.Add(SettingsUi.Section(L("Shape")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Corner radius"), SettingsUi.Slider(
                Theme.CornerRadiusRange.Min, Theme.CornerRadiusRange.Max, 1, theme.CornerRadius, Whole,
                value => Change(t => t with { CornerRadius = Math.Round(value) }))),
            SettingsUi.Card(L("Shadow"), SettingsUi.Toggle(theme.Shadow, on => Change(t => t with { Shadow = on })))));

        // Animation: bounce is the damping the other way round, 0 for none.
        column.Children.Add(SettingsUi.Section(L("Animation")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Duration"), SettingsUi.Slider(
                Theme.ResponseRange.Min, Theme.ResponseRange.Max, 0.01, theme.Spring.Response, Two,
                value => Change(t => t with { Spring = t.Spring with { Response = Math.Round(value, 2) } }))),
            SettingsUi.Card(L("Bounce"), SettingsUi.Slider(
                0, 1 - Theme.DampingRange.Min, 0.01, 1 - theme.Spring.Damping, Two,
                value => Change(t => t with { Spring = t.Spring with { Damping = Math.Round(1 - value, 2) } })))));
    }
}
