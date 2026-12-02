namespace Cumba.Core.Notch;

/// <summary>The display the notch and panel are on, as the Mac's "Show the Panel On".</summary>
public enum PanelScreen
{
    /// <summary>The laptop's own screen; the Mac's "display with a notch" (raw value "notched").</summary>
    BuiltIn,
    /// <summary>The main (primary) display.</summary>
    Main,
    /// <summary>The display with the pointer; the panel moves when the pointer changes displays.</summary>
    Pointer,
}

/// <summary>A display the panel could be on.</summary>
/// <param name="IsPrimary">Windows' main display.</param>
/// <param name="IsBuiltIn">A laptop's own panel (an internal or embedded output).</param>
public readonly record struct ScreenCandidate(bool IsPrimary, bool IsBuiltIn);

public static class PanelScreens
{
    /// <summary>The settings key, the same as the Mac's.</summary>
    public const string Key = "panelScreen";

    public static PanelScreen Parse(string? raw) => raw switch
    {
        "main" => PanelScreen.Main,
        "pointer" => PanelScreen.Pointer,
        _ => PanelScreen.BuiltIn,
    };

    public static string RawValue(PanelScreen screen) => screen switch
    {
        PanelScreen.Main => "main",
        PanelScreen.Pointer => "pointer",
        _ => "notched",
    };

    /// <summary>
    /// The index of the display to use. The built-in display falls back to the main one (a
    /// desktop computer, or a laptop with its lid closed), as the Mac's virtual notch does; the
    /// pointer's display to the main one when the pointer's isn't known. -1 with no displays.
    /// </summary>
    public static int Choose(IReadOnlyList<ScreenCandidate> screens, PanelScreen choice, int? pointerScreen)
    {
        if (screens.Count == 0)
        {
            return -1;
        }
        var main = 0;
        for (var i = 0; i < screens.Count; i++)
        {
            if (screens[i].IsPrimary)
            {
                main = i;
                break;
            }
        }
        switch (choice)
        {
            case PanelScreen.BuiltIn:
                for (var i = 0; i < screens.Count; i++)
                {
                    if (screens[i].IsBuiltIn)
                    {
                        return i;
                    }
                }
                return main;
            case PanelScreen.Pointer when pointerScreen is { } index && index >= 0 && index < screens.Count:
                return index;
            default:
                return main;
        }
    }
}
