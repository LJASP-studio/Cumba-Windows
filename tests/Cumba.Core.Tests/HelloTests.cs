using System.Numerics;
using Cumba.Core.Themes;
using Cumba.Core.Notch;
using Cumba.Core.Welcome;

namespace Cumba.Core.Tests;

public static class HelloTests
{
    [Test]
    public static void TheWordIsOneUnbrokenStroke()
    {
        var curves = HelloShape.Curves;
        Expect.Equal(78, curves.Count);
        Expect.Equal(new Vector2(18, 150), curves[0].From);
        Expect.Equal(new Vector2(336, 101), curves[^1].To);
        for (var i = 1; i < curves.Count; i++)
        {
            Expect.Equal(curves[i - 1].To, curves[i].From);
        }
        // The pen turns sharply at the foot of the h: the second run starts there.
        Expect.Equal(new Vector2(58, 151), curves[12].From);
    }

    [Test]
    public static void TheWordFitsItsBoxCentered()
    {
        var fitted = HelloShape.Fitted(260, 120);
        Expect.Near(22, fitted[0].From.X, 0.01);
        Expect.Near(100, fitted[0].From.Y, 0.01);
        Expect.Near(234, fitted[^1].To.X, 0.01);
    }

    [Test]
    public static void ThePenMovesOnlyForwardAndSlowsInTurns()
    {
        var pace = HelloShape.Pace();
        Expect.Equal(new HelloKey(0, 0), pace[0]);
        Expect.Near(1, pace[^1].Time, 1e-6);
        Expect.Near(1, pace[^1].Length, 1e-6);
        for (var i = 1; i < pace.Count; i++)
        {
            Expect.True(pace[i].Time > pace[i - 1].Time);
            Expect.True(pace[i].Length >= pace[i - 1].Length);
        }
        // Turning costs time, so time and length part ways along the word.
        Expect.True(pace.Any(k => Math.Abs(k.Time - k.Length) > 0.02));
    }

    [Test]
    public static void TheWritingStartsAndEndsGently()
    {
        // At half of the curve's progress, 35 % of the time has passed (0.3, 0, 0.3, 1).
        Expect.Near(0.35, HelloShape.EaseInverse(0.5f), 1e-4);
        Expect.Equal(0f, HelloShape.EaseInverse(0));
        Expect.Equal(1f, HelloShape.EaseInverse(1));
        var keys = HelloShape.Keys(240);
        Expect.True(keys.Count <= 241);
        Expect.True(keys.Count > 100);
        Expect.Equal(new HelloKey(0, 0), keys[0]);
        Expect.Near(1, keys[^1].Time, 1e-6);
        Expect.Near(1, keys[^1].Length, 1e-6);
        for (var i = 1; i < keys.Count; i++)
        {
            Expect.True(keys[i].Time > keys[i - 1].Time);
            Expect.True(keys[i].Length >= keys[i - 1].Length);
        }
    }

    [Test]
    public static void TheNotchMakesRoomForTheWord()
    {
        var g = new NotchGeometry(new PanelSize(), TabBarStyle.Compact, 1);
        Expect.Equal(Math.Max(g.ClosedSize.Width + 120, 340), g.GreetingSize.Width);
        Expect.Equal(g.ClosedSize.Height + 132, g.GreetingSize.Height);
        // The word sits under the closed notch, inside the greeting, centered like it.
        Expect.Near(g.GreetingRect.CenterX, g.HelloRect.CenterX);
        Expect.True(g.HelloRect.Bottom <= g.GreetingRect.Bottom);
        // A small panel still leaves the window room for the greeting and its shadow.
        var small = new NotchGeometry(new PanelSize(), TabBarStyle.Compact, 1, openWidth: 200, largestOpenWidth: 200);
        Expect.True(small.CanvasSize.Width >= small.GreetingRegion.Right);
        Expect.True(small.GreetingRegion.X >= 0);
        Expect.True(small.CanvasSize.Height >= small.GreetingRegion.Bottom);
    }
}
