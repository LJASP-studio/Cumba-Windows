using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets.Mirror;

/// <summary>
/// The Mac's Mirror: the camera facing you, flipped like a real mirror. The camera starts
/// only when you click the widget and stops when the panel closes (and when the widget leaves
/// the panel). With camera access off in Windows' privacy settings, or no camera at all, it
/// says so and offers the way to that setting.
/// </summary>
internal sealed class MirrorWidget : PanelWidget
{
    public const string Kind = "mirror";
    public const string PrivacySettings = "ms-settings:privacy-webcam";

    private enum State
    {
        Off,
        Starting,
        On,
        Denied,
        NoCamera,
    }

    private readonly Localizer strings;
    private readonly CameraSession camera = new();
    private readonly MediaPlayerElement preview = new()
    {
        AreTransportControlsEnabled = false,
        AutoPlay = false,
        Stretch = Stretch.UniformToFill,
        // A mirror shows you flipped, like a real one.
        RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
        RenderTransform = new ScaleTransform { ScaleX = -1 },
        IsHitTestVisible = false,
    };
    private readonly Grid frame = new() { Background = PanelLook.Clear };
    private State state;

    public static WidgetInfo Info { get; } = new(
        Kind, "Mirror", "Your camera as a quick mirror", "web.camera", WidgetParts.Gray, c => new MirrorWidget(c), Preferences.MirrorSettings.Build);

    public MirrorWidget(WidgetContext context)
    {
        strings = context.Strings;
        frame.Children.Add(preview);
        WidgetParts.RoundClip(frame, 14);
        WidgetParts.OnClick(frame, TurnOff);
        ToolTipService.SetToolTip(frame, strings["Click to turn the camera off"]);
        AutomationProperties.SetName(frame, strings["Camera mirror"]);
    }

    /// <summary>The last start was refused by Windows' privacy setting; Settings says so.</summary>
    public static bool WasDenied { get; private set; }

    public override void Close() => TurnOff();

    protected override void OnScreenChanged()
    {
        if (!IsOnScreen)
        {
            TurnOff();
        }
        else if (state is State.Denied or State.NoCamera)
        {
            // Access may have been turned on, or a camera plugged in, meanwhile: a click tries again.
            Show(State.Off);
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        // The picture fills the whole widget, as on the Mac; everything else keeps the card's padding.
        Padding = new Thickness(state == State.On ? 0 : Padding10);
        Children.Add(state switch
        {
            State.On => frame,
            State.Denied => Notice(look, PrivacyButton(look)),
            State.NoCamera => Notice(look, Caption(look, strings["win-mirror-no-camera"])),
            _ => Prompt(look),
        });
    }

    private async void TurnOn()
    {
        if (state is State.Starting or State.On || !IsOnScreen)
        {
            return;
        }
        Show(State.Starting);
        try
        {
            var outcome = await camera.StartAsync(preview);
            WasDenied = outcome == CameraOutcome.Denied;
            if (!IsOnScreen && outcome == CameraOutcome.Started)
            {
                // The panel closed while the camera was starting.
                camera.Stop(preview);
                outcome = CameraOutcome.Cancelled;
            }
            Show(outcome switch
            {
                CameraOutcome.Started => State.On,
                CameraOutcome.Denied => State.Denied,
                CameraOutcome.NoCamera => State.NoCamera,
                _ => State.Off,
            });
        }
        catch (Exception e)
        {
            Log.Write($"mirror start failed: {e.GetType().Name}");
            Show(State.Off);
        }
    }

    private void TurnOff()
    {
        camera.Stop(preview);
        if (state is State.On or State.Starting)
        {
            Show(State.Off);
        }
    }

    private void Show(State next)
    {
        state = next;
        Render();
    }

    /// <summary>"Click to Show the Camera" under the camera symbol; the whole widget is the button.</summary>
    private Grid Prompt(PanelLook look)
    {
        var stack = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var icon = WidgetParts.Icon("", look.Size(22), look.Secondary);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        stack.Children.Add(icon);
        var text = Caption(look, strings["Click to Show the Camera"]);
        text.TextAlignment = TextAlignment.Center;
        stack.Children.Add(text);
        var button = new Grid { Background = PanelLook.Clear, Opacity = state == State.Starting ? 0.5 : 1 };
        button.Children.Add(stack);
        AutomationProperties.SetName(button, strings["Click to Show the Camera"]);
        WidgetParts.OnClick(button, TurnOn);
        return button;
    }

    /// <summary>The header, then what's wrong and what to do.</summary>
    private StackPanel Notice(PanelLook look, UIElement content)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(WidgetParts.Header(look, "web.camera", strings["Mirror"], WidgetParts.Gray));
        stack.Children.Add(content);
        return stack;
    }

    /// <summary>Opens Windows' camera privacy page, where camera access for desktop apps is turned on.</summary>
    private PanelButton PrivacyButton(PanelLook look)
    {
        var label = Caption(look, strings["Open Privacy Settings"]);
        label.Foreground = look.Foreground;
        label.TextAlignment = TextAlignment.Center;
        label.Margin = new Thickness(8, 4, 8, 4);
        var button = new PanelButton(label) { Label = strings["Open Privacy Settings"], IsSelected = true, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += OpenPrivacySettings;
        return button;
    }

    public static async void OpenPrivacySettings()
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(PrivacySettings));
        }
        catch (Exception e)
        {
            Log.Write($"privacy settings failed to open: {e.GetType().Name}");
        }
    }

    private static TextBlock Caption(PanelLook look, string text) => new()
    {
        Text = text,
        FontSize = look.Size(PanelLook.Caption),
        FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
        Foreground = look.Secondary,
        TextWrapping = TextWrapping.Wrap,
    };
}
