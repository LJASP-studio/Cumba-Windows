using System.Numerics;
using Cumba.Core.Localization;
using Cumba.Core.Teleprompter;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets.Teleprompter;

/// <summary>
/// The Mac's Teleprompter: the script, written in Settings, scrolls under the camera so you
/// keep eye contact while reading. It moves on the compositor (one linear animation per
/// run, no per-frame work) and only while running; closing the panel pauses it. While it's
/// on screen the notch window is left out of screen sharing and recordings, unless that's
/// turned off in Settings.
/// </summary>
internal sealed class TeleprompterWidget : PanelWidget
{
    public const string Kind = "teleprompter";

    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly TeleprompterClock clock = new();
    private readonly Grid host = new() { Background = PanelLook.Clear };
    private readonly Canvas canvas = new();
    private readonly TextBlock text = new()
    {
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center,
        FontWeight = Microsoft.UI.Text.FontWeights.Medium,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };
    private readonly Visual textVisual;
    private PanelButton? play;
    private FontIcon? playIcon;
    private string script = "";
    private double textHeight;
    /// <summary>The window held out of screen capture, or zero.</summary>
    private IntPtr shielded;
    private Panel? hostParent;

    public static WidgetInfo Info { get; } = new(
        Kind, "Teleprompter", "Scrolls your script under the camera while you talk", "text.aligncenter", WidgetParts.Red,
        c => new TeleprompterWidget(c), Preferences.TeleprompterSettings.Build);

    public TeleprompterWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        // The text sits on a canvas, so it's as tall as it needs; the host shows the part in view.
        canvas.Children.Add(text);
        host.Children.Add(canvas);
        host.SizeChanged += (_, e) =>
        {
            text.Width = e.NewSize.Width;
            host.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        };
        text.SizeChanged += (_, e) =>
        {
            textHeight = e.NewSize.Height;
            Scroll();
        };
        ElementCompositionPreview.SetIsTranslationEnabled(text, true);
        textVisual = ElementCompositionPreview.GetElementVisual(text);
        script = Script;
        context.Model.Changed += OnModelChanged;
    }

    private string Script => context.Model.Settings.GetText(TeleprompterOptions.TextKey) ?? "";

    private double Speed => TeleprompterOptions.Clamp(
        context.Model.Settings.GetNumber(TeleprompterOptions.SpeedKey, TeleprompterOptions.DefaultSpeed), TeleprompterOptions.SpeedRange);

    private double FontSize => TeleprompterOptions.Clamp(
        context.Model.Settings.GetNumber(TeleprompterOptions.FontSizeKey, TeleprompterOptions.DefaultFontSize), TeleprompterOptions.FontSizeRange);

    private bool HidesFromCapture =>
        context.Model.Settings.GetFlag(TeleprompterOptions.HidesFromCaptureKey, TeleprompterOptions.DefaultHidesFromCapture);

    public override void Close()
    {
        context.Model.Changed -= OnModelChanged;
        Pause();
        Unshield();
    }

    protected override void OnScreenChanged()
    {
        if (!IsOnScreen)
        {
            Pause();
        }
        UpdateShield();
    }

    private void OnModelChanged(ModelChange what)
    {
        if (!what.HasFlag(ModelChange.Widgets))
        {
            return;
        }
        var next = Script;
        if (next != script)
        {
            var hadScript = script.Length > 0;
            script = next;
            if (script.Length == 0)
            {
                clock.Restart();
            }
            if (hadScript != (script.Length > 0))
            {
                Render();
            }
            else
            {
                text.Text = script;
            }
        }
        clock.SetSpeed(DateTimeOffset.Now, Speed);
        ApplyFont();
        Scroll();
        UpdateShield();
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        // The text view is kept across renders; take it out of the grid it was put in.
        hostParent?.Children.Remove(host);
        hostParent = null;
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (script.Length == 0)
        {
            grid.Children.Add(new TextBlock
            {
                Text = strings["Add your script in Settings > Widgets."],
                FontSize = look.Size(PanelLook.Caption),
                FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
                Foreground = look.Secondary,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        else
        {
            text.Text = script;
            text.Foreground = look.Foreground;
            text.FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily;
            ApplyFont();
            grid.Children.Add(host);
            hostParent = grid;
        }
        var buttons = Buttons(look);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);
        Children.Add(grid);
        UpdatePlay();
        Scroll();
    }

    private StackPanel Buttons(PanelLook look)
    {
        playIcon = WidgetParts.Icon("", look.Size(PanelLook.Body), look.Foreground);
        play = new PanelButton(playIcon) { IsSelected = true };
        play.Click += () =>
        {
            if (clock.IsRunning)
            {
                Pause();
            }
            else
            {
                Start();
            }
        };
        var back = new PanelButton(WidgetParts.Icon("", look.Size(PanelLook.Body), look.Foreground)) { Label = strings["Back to Start"] };
        back.Click += Restart;
        var stack = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(play);
        stack.Children.Add(back);
        return stack;
    }

    private void Start()
    {
        if (clock.Start(DateTimeOffset.Now, Speed, hasScript: script.Length > 0))
        {
            UpdatePlay();
            Scroll();
        }
    }

    private void Pause()
    {
        if (clock.Pause(DateTimeOffset.Now))
        {
            UpdatePlay();
            Scroll();
        }
    }

    private void Restart()
    {
        clock.Restart();
        UpdatePlay();
        Scroll();
    }

    private void UpdatePlay()
    {
        // While the script runs the panel stays open, as on the Mac.
        context.Panel.KeepOpen(clock.IsRunning);
        if (play is null || playIcon is null)
        {
            return;
        }
        playIcon.Glyph = clock.IsRunning ? "" : "";
        play.Label = strings[clock.IsRunning ? "Pause" : "Start"];
        play.IsActive = script.Length > 0;
    }

    /// <summary>The Mac's text: medium weight at the chosen size, with 30 % of it between lines.</summary>
    private void ApplyFont()
    {
        var size = FontSize;
        text.FontSize = size;
        text.LineHeight = TeleprompterOptions.LineHeight(size);
    }

    /// <summary>
    /// Puts the text where the clock says and, while running, hands the rest of the way to
    /// the compositor: one linear move to the end at the run's speed.
    /// </summary>
    private void Scroll()
    {
        textVisual.StopAnimation("Translation.Y");
        var offset = TeleprompterClock.Visible(clock.Offset(DateTimeOffset.Now), textHeight);
        textVisual.Properties.InsertVector3("Translation", new Vector3(0, (float)-offset, 0));
        if (!clock.IsRunning || textHeight <= 0)
        {
            return;
        }
        var remaining = TeleprompterClock.Remaining(offset, textHeight, clock.Speed);
        if (remaining < TimeSpan.FromMilliseconds(20))
        {
            return;
        }
        var compositor = textVisual.Compositor;
        var move = compositor.CreateScalarKeyFrameAnimation();
        move.InsertKeyFrame(0, (float)-offset);
        move.InsertKeyFrame(1, (float)-textHeight, compositor.CreateLinearEasingFunction());
        move.Duration = remaining;
        textVisual.StartAnimation("Translation.Y", move);
    }

    /// <summary>Out of screen capture while on screen with the setting on; back in otherwise.</summary>
    private void UpdateShield()
    {
        if (IsOnScreen && HidesFromCapture)
        {
            var window = WidgetParts.WindowOf(this);
            if (window != shielded)
            {
                Unshield();
                CaptureShield.Hold(window);
                shielded = window;
            }
        }
        else
        {
            Unshield();
        }
    }

    private void Unshield()
    {
        if (shielded != IntPtr.Zero)
        {
            CaptureShield.Release(shielded);
            shielded = IntPtr.Zero;
        }
    }
}
