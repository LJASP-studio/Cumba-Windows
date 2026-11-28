using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace Cumba.Shell;

/// <summary>
/// The Windows settings the notch follows: transparency and animation effects, high contrast,
/// and the taskbar's light or dark look (for the tray icon). Read again on WM_SETTINGCHANGE.
/// </summary>
internal sealed record SystemLook
{
    /// <summary>Settings > Personalization > Colors > Transparency effects.</summary>
    public bool TransparencyEnabled { get; init; } = true;

    /// <summary>Settings > Accessibility > Visual effects > Animation effects.</summary>
    public bool AnimationsEnabled { get; init; } = true;

    public bool HighContrast { get; init; }

    /// <summary>The taskbar is light ("Choose your default Windows mode").</summary>
    public bool TaskbarIsLight { get; init; }

    public static SystemLook Read()
    {
        var ui = new UISettings();
        bool highContrast;
        try
        {
            highContrast = new AccessibilitySettings().HighContrast;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            highContrast = false;
        }
        return new SystemLook
        {
            TransparencyEnabled = ui.AdvancedEffectsEnabled,
            AnimationsEnabled = ui.AnimationsEnabled,
            HighContrast = highContrast,
            TaskbarIsLight = ReadTaskbarIsLight(),
        };
    }

    private static bool ReadTaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }
}
