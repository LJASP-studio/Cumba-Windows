using System.Globalization;
using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.Core.Welcome;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Notch;

/// <summary>
/// The Mac's greeting: on the first start, and from Settings > General, the closed notch
/// opens to write "hello" under it and closes again 4.3 s later. Not while the notch is
/// hidden or open; opening the panel ends it.
/// </summary>
internal sealed partial class NotchWindow
{
    private HelloStroke? hello;
    private bool greeting;
    /// <summary>The greeting's timers, held until they fire: a timer nothing holds can be collected before it ticks.</summary>
    private readonly HashSet<DispatcherQueueTimer> helloTimers = [];

    /// <summary>The panel opened (on the UI thread); the welcome window checks off its first step.</summary>
    public event Action? PanelOpened;

    /// <summary>Whether the shape is the greeting's now: greeting, and the panel isn't open.</summary>
    private bool ShowsGreeting => greeting && !shown.IsOpen();

    /// <param name="done">Runs once the notch has closed again, or at once when it can't greet now.</param>
    public void SayHello(Action? done = null)
    {
        if (greeting || isHidden || driver.State.IsOpen() || hello is null)
        {
            done?.Invoke();
            return;
        }
        greeting = true;
        Log.Write($"hello");
        MoveShape(ThemeLook.SpringFor(model.Theme, opening: true), jump: false);
        fill.SetShadow(model.Theme.Shadow, animate: true);
        hello.Play(reduceMotion: !model.Look.AnimationsEnabled);
        After(HelloShape.Shown, () =>
        {
            EndGreeting();
            // As the Mac: the notch closes before anything else comes up.
            After(TimeSpan.FromSeconds(0.5), () => done?.Invoke());
        });
    }

    /// <summary>The word fades and, unless the panel opened meanwhile, the notch closes.</summary>
    private void EndGreeting()
    {
        if (!greeting)
        {
            return;
        }
        greeting = false;
        Log.Write($"hello done");
        hello?.Hide();
        if (!shown.IsOpen())
        {
            MoveShape(ThemeLook.SpringFor(model.Theme, opening: false), jump: false);
            fill.SetShadow(false, animate: true);
        }
    }

    /// <summary>Under the closed notch, centered, and clipped by the shape as it grows.</summary>
    private void PlaceHello()
    {
        if (hello is null)
        {
            return;
        }
        var rect = geometry.HelloRect;
        hello.Margin = new Thickness(rect.X, rect.Y, 0, 0);
        ElementCompositionPreview.GetElementVisual(hello).Clip = motion.Compositor.CreateGeometricClip(
            motion.Body(rect.X.ToString(CultureInfo.InvariantCulture), dy: -(float)rect.Y));
    }

    private void After(TimeSpan delay, Action action)
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = delay;
        timer.IsRepeating = false;
        timer.Tick += (sender, _) =>
        {
            sender.Stop();
            helloTimers.Remove(sender);
            action();
        };
        helloTimers.Add(timer);
        timer.Start();
    }
}
