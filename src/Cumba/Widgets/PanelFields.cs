using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// A text field in a widget, like the Mac's plain fields on the panel: no border or fill of
/// its own, the panel's font and colors. The notch never takes focus by itself, so a click
/// into the field asks it for the keyboard first, as the tab name field does.
/// </summary>
internal static class PanelFields
{
    public static TextBox Make(PanelLook look, PanelControl panel, string placeholder, string automationId, bool multiline = false)
    {
        var box = new TextBox
        {
            PlaceholderText = placeholder,
            FontSize = look.Size(PanelLook.Callout),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            Background = PanelLook.Clear,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2, 0, 2),
            MinHeight = 0,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            IsSpellCheckEnabled = multiline,
        };
        foreach (var state in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            box.Resources["TextControlBackground" + state] = PanelLook.Clear;
            box.Resources["TextControlBorderBrush" + state] = PanelLook.Clear;
            box.Resources["TextControlForeground" + state] = look.Foreground;
            box.Resources["TextControlPlaceholderForeground" + state] = look.Secondary;
        }
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        AutomationProperties.SetAutomationId(box, automationId);
        AutomationProperties.SetName(box, placeholder);
        // Windows hands focus to a field when the panel's pages are built again; without the
        // keyboard that only shows a caret where typing doesn't go, so the field lets it go.
        box.GotFocus += (_, _) => box.DispatcherQueue.TryEnqueue(() =>
        {
            if (!panel.HasKeyboard() && box.FocusState != FocusState.Unfocused)
            {
                panel.ParkFocus();
            }
        });
        box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            panel.WantKeyboard();
            box.DispatcherQueue.TryEnqueue(() => box.Focus(FocusState.Pointer));
        }), handledEventsToo: true);
        return box;
    }

    /// <summary>Takes the keyboard and puts the caret in the field, as a click into it does.</summary>
    public static void Focus(TextBox box, PanelControl panel)
    {
        panel.WantKeyboard();
        box.DispatcherQueue.TryEnqueue(() =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectionStart = box.Text.Length;
        });
    }

    /// <summary>
    /// After the panel built its pages again (it grew, or the tabs changed), the caret goes
    /// back into the new field, but only while the notch still has the keyboard.
    /// </summary>
    public static bool Refocus(TextBox box, PanelControl panel)
    {
        if (!panel.HasKeyboard())
        {
            return false;
        }
        box.DispatcherQueue.TryEnqueue(() =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectionStart = box.Text.Length;
        });
        return true;
    }

    /// <summary>Gives the keyboard back to the app that had it; the text stays for later.</summary>
    public static void Leave(PanelControl panel) => panel.KeyboardDone();
}
