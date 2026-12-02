using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// The panel's modes, as on the Mac: "+" shows the widget gallery and the edit button the
/// tab editor in place of the open tab, with their title and Done in the top band. Picking
/// another tab closes the gallery; the editor follows the open tab. Closing the panel ends both.
/// </summary>
internal sealed partial class PanelView
{
    private readonly TabActions bandActions;
    private readonly TabActions topActions;
    private readonly TabActions bottomActions;
    private readonly TextBlock modeTitle = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeights.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxLines = 1,
    };
    private readonly TextBlock doneLabel = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 3, 8, 3), MaxLines = 1 };
    private readonly PanelButton done;
    private readonly Grid modeHost = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly PanelGallery gallery;
    private readonly PanelTabEditor editor;
    private string? galleryTabId;
    private bool barOnTop;
    private bool barAtBottom;

    public PanelMode Mode { get; private set; }

    public event Action<PanelMode>? ModeChanged;

    /// <summary>The tab name field was clicked: the notch should take the keyboard.</summary>
    public event Action? KeyboardWanted;

    /// <summary>Enter or Esc in the name field: the keyboard can go back.</summary>
    public event Action? KeyboardDone;

    /// <summary>Two-finger swipes move between tabs only while a tab's widgets show.</summary>
    public bool AllowsSwipes => Mode == PanelMode.Tab && !ShowsBanner;

    private void SetUpModes()
    {
        band.Children.Add(modeTitle);
        SetColumn(bandActions, 1);
        band.Children.Add(bandActions);
        SetColumn(done, 1);
        band.Children.Add(done);
        modeHost.Children.Add(gallery);
        modeHost.Children.Add(editor);
        gallery.Added += () => SetMode(PanelMode.Tab);
        editor.KeyboardWanted += () => KeyboardWanted?.Invoke();
        editor.KeyboardDone += () => KeyboardDone?.Invoke();
        pages.OpenGallery = () => SetMode(PanelMode.Gallery);
        ApplyMode();
    }

    public void SetMode(PanelMode mode)
    {
        if (Mode == PanelMode.Editor && mode != PanelMode.Editor)
        {
            editor.CommitName();
        }
        var changed = mode != Mode;
        Mode = mode;
        if (look is not null && tabs.Current is { } tab)
        {
            if (mode == PanelMode.Gallery)
            {
                galleryTabId = tab.Id;
                gallery.Show(look, tab);
            }
            else if (mode == PanelMode.Editor)
            {
                editor.Show(look, tab);
            }
        }
        ApplyMode();
        if (changed)
        {
            ModeChanged?.Invoke(mode);
        }
    }

    private void ToggleMode(PanelMode mode) => SetMode(Mode == mode ? PanelMode.Tab : mode);

    /// <summary>After a tab change or a new layout: the editor shows the open tab, the gallery closes on another tab.</summary>
    private void FollowTab()
    {
        if (look is null || tabs.Current is not { } tab)
        {
            return;
        }
        if (Mode == PanelMode.Gallery)
        {
            if (tab.Id == galleryTabId)
            {
                gallery.Show(look, tab);
            }
            else
            {
                SetMode(PanelMode.Tab);
            }
        }
        else if (Mode == PanelMode.Editor)
        {
            editor.Show(look, tab);
        }
    }

    private void RefreshModes(PanelLook newLook)
    {
        modeTitle.FontSize = newLook.Size(PanelLook.Body);
        modeTitle.FontFamily = newLook.Font ?? FontFamily.XamlAutoFontFamily;
        modeTitle.Foreground = newLook.Foreground;
        // Its own key: "Done" alone is also the finished state, which other languages word differently.
        doneLabel.Text = model.Strings["tab-editing-done"];
        doneLabel.FontSize = newLook.Size(PanelLook.Callout);
        doneLabel.FontFamily = newLook.Font ?? FontFamily.XamlAutoFontFamily;
        doneLabel.Foreground = newLook.Accent;
        AutomationProperties.SetName(done, doneLabel.Text);
        bandActions.Refresh(newLook, model.Strings);
        ApplyMode();
    }

    /// <summary>
    /// The band shows the mode's title and Done, else the top tab bar or, when the tabs aren't
    /// in the panel, the tab actions beside the pin; the page, the gallery or the editor below.
    /// </summary>
    private void ApplyMode()
    {
        var tabMode = Mode == PanelMode.Tab;
        modeTitle.Text = Mode == PanelMode.Gallery ? model.Strings["Add a Widget"] : model.Strings["Edit Tab"];
        modeTitle.Visibility = Show(!tabMode);
        done.Visibility = Show(!tabMode);
        topBar.Visibility = Show(barOnTop && tabMode);
        bottomBar.Visibility = Show(barAtBottom);
        bandActions.Visibility = Show(tabMode && !barOnTop && !barAtBottom);
        pager.Visibility = Show(tabMode && !ShowsBanner);
        modeHost.Visibility = Show(!tabMode && !ShowsBanner);
        gallery.Visibility = Show(Mode == PanelMode.Gallery);
        editor.Visibility = Show(Mode == PanelMode.Editor);
        bandActions.Show(Mode);
        topActions.Show(Mode);
        bottomActions.Show(Mode);

        static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    }
}
