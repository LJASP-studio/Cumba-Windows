using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Notch;

/// <summary>
/// The notch never takes focus, except while a tab's name, a to-do or a note is typed in the
/// panel (the Mac's panel becomes key only for text input too): it comes to the front then, and gives the
/// keyboard back to the app that had it on Enter, Esc, Done or when the panel closes.
/// </summary>
internal sealed partial class NotchWindow
{
    private bool hasKeyboard;
    private IntPtr keyboardOwner;
    /// <summary>The window that was active before the notch last became active.</summary>
    private IntPtr activatedFrom;

    private void TakeKeyboard()
    {
        if (hasKeyboard)
        {
            return;
        }
        // A click into the field can already have brought the notch forward when Cumba's own
        // Settings window was in front (same thread); then the keyboard goes back there.
        var foreground = Native.GetForegroundWindow();
        keyboardOwner = foreground == hwnd ? activatedFrom : foreground;
        hasKeyboard = true;
        SetActivatable(true);
        // Allowed: the click on the name field was the last input, and it was ours.
        Native.SetForegroundWindow(hwnd);
        Log.Write($"keyboard taken");
    }

    private void ReturnKeyboard()
    {
        if (!hasKeyboard)
        {
            return;
        }
        hasKeyboard = false;
        ParkFocus();
        SetActivatable(false);
        var given = Native.GetForegroundWindow() == hwnd && keyboardOwner != IntPtr.Zero
            && Native.SetForegroundWindow(keyboardOwner);
        keyboardOwner = IntPtr.Zero;
        Log.Write($"keyboard returned given={given}");
    }

    private void OnActivate(bool active, IntPtr other)
    {
        if (active)
        {
            activatedFrom = other;
        }
        else
        {
            KeyboardLost();
        }
    }

    /// <summary>Another window took the keyboard (a click elsewhere): nothing to give back.</summary>
    private void KeyboardLost()
    {
        if (!hasKeyboard)
        {
            return;
        }
        hasKeyboard = false;
        keyboardOwner = IntPtr.Zero;
        ParkFocus();
        SetActivatable(false);
    }

    /// <summary>Without the keyboard no field keeps a blinking caret.</summary>
    private void ParkFocus() => focusPark.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);

    private void SetActivatable(bool activatable)
    {
        var ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex = activatable ? ex & ~Native.WS_EX_NOACTIVATE : ex | Native.WS_EX_NOACTIVATE;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }
}
