using Cumba.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>What the open panel shows in place of the open tab's widgets, as on the Mac.</summary>
internal enum PanelMode
{
    Tab,
    /// <summary>Every widget not in the open tab yet, to add with one click.</summary>
    Gallery,
    /// <summary>The open tab's name, symbol and place, and its widgets' order.</summary>
    Editor,
}

/// <summary>
/// The Mac's tab actions: "+" opens the widget gallery for the open tab, the second button
/// edits the tab. Both show which mode is on.
/// </summary>
internal sealed class TabActions : StackPanel
{
    /// <summary>Segoe Fluent Icons: Add and Edit.</summary>
    public const string PlusGlyph = "";
    private const string EditGlyph = "";

    private readonly PanelButton add;
    private readonly PanelButton edit;
    private readonly FontIcon addIcon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = PlusGlyph };
    private readonly FontIcon editIcon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = EditGlyph };

    public TabActions(Action<PanelMode> toggle)
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        VerticalAlignment = VerticalAlignment.Center;
        add = new PanelButton(addIcon, size: 24) { Role = PanelRole.Toggle };
        add.Click += () => toggle(PanelMode.Gallery);
        edit = new PanelButton(editIcon, size: 24) { Role = PanelRole.Toggle };
        edit.Click += () => toggle(PanelMode.Editor);
        Children.Add(add);
        Children.Add(edit);
    }

    public void Refresh(PanelLook look, Localizer strings)
    {
        addIcon.FontSize = editIcon.FontSize = look.Size(PanelLook.Callout);
        addIcon.Foreground = editIcon.Foreground = look.Foreground;
        add.Label = strings["Add Widget"];
        edit.Label = strings["Edit Tab"];
    }

    public void Show(PanelMode mode)
    {
        add.IsSelected = mode == PanelMode.Gallery;
        edit.IsSelected = mode == PanelMode.Editor;
    }
}
