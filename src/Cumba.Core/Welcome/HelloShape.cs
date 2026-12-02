using System.Numerics;

namespace Cumba.Core.Welcome;

/// <summary>A cubic Bézier piece of the word, in the design's coordinates (y down).</summary>
public readonly record struct HelloCurve(Vector2 From, Vector2 C1, Vector2 C2, Vector2 To)
{
    public Vector2 Point(float t)
    {
        var u = 1 - t;
        return u * u * u * From + 3 * u * u * t * C1 + 3 * u * t * t * C2 + t * t * t * To;
    }

    public HelloCurve Placed(float scale, Vector2 origin) =>
        new(origin + From * scale, origin + C1 * scale, origin + C2 * scale, origin + To * scale);
}

/// <summary>A point of the writing: at this share of the time, this share of the word is written.</summary>
public readonly record struct HelloKey(float Time, float Length);

/// <summary>
/// "hello" in one connected stroke, the Mac's drawing for Cumba: a smooth curve runs through
/// the points a pen passes, and trimming it from 0 to 1 writes the word. The pen slows in
/// tight turns, as a hand does, and the whole stroke starts and ends gently.
/// </summary>
public static class HelloShape
{
    public static readonly Vector2 DesignSize = new(360, 180);

    /// <summary>The Mac's timing: a short wait, then 2.7 s of writing; the notch shows it 4.3 s in all.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.35);
    public static readonly TimeSpan WritingTime = TimeSpan.FromSeconds(2.7);
    public static readonly TimeSpan Shown = TimeSpan.FromSeconds(4.3);

    /// <summary>Points the pen passes. Each run is one smooth curve; the pen turns sharply where the next starts (the foot of the h).</summary>
    private static readonly float[][] Runs =
    [
        // Lead-in, the h's loop and its stem.
        [18, 150, 42, 141, 66, 120, 85, 92, 97, 62, 100, 40, 94, 27, 85, 24, 77, 31, 72, 50, 67, 82, 62, 117, 58, 151],
        [
            // The h's arch.
            58, 151, 61, 132, 68, 117, 79, 107, 91, 105, 99, 112, 102, 127, 104, 142, 110, 151, 121, 152, 133, 146,
            // e
            149, 136, 162, 124, 168, 113, 165, 104, 155, 102, 146, 109, 143, 124, 147, 140, 157, 150, 171, 151, 184, 145,
            // l
            198, 129, 212, 105, 222, 78, 227, 53, 225, 34, 217, 25, 207, 27, 201, 42, 196, 74, 193, 108, 194, 133, 200, 148, 211, 152, 224, 146,
            // l
            238, 128, 251, 102, 260, 74, 265, 50, 262, 33, 254, 25, 244, 28, 238, 44, 234, 76, 232, 110, 234, 134, 240, 148, 251, 152, 263, 146,
            // o: up its left side, over the top, around, up again and out with the tail.
            270, 132, 276, 117, 285, 107, 296, 106, 304, 114, 306, 129, 302, 143, 292, 151, 281, 150, 274, 141, 273, 129, 278, 119, 288, 115, 298, 117,
            308, 116, 321, 110, 336, 101,
        ],
    ];

    /// <summary>The whole word as cubic curves, in design coordinates.</summary>
    public static IReadOnlyList<HelloCurve> Curves { get; } = Runs.SelectMany(run => Smooth(Points(run))).ToList();

    /// <summary>The word scaled to fit a box and centered in it, as the Mac's shape fits its rect.</summary>
    public static IReadOnlyList<HelloCurve> Fitted(float width, float height)
    {
        var scale = Math.Min(width / DesignSize.X, height / DesignSize.Y);
        var origin = new Vector2(width / 2, height / 2) - DesignSize * scale / 2;
        return Curves.Select(c => c.Placed(scale, origin)).ToList();
    }

    /// <summary>
    /// How far along the word the pen is over time: each radian the pen turns costs as long as
    /// nine points of line. Both lists run from 0 to 1.
    /// </summary>
    public static IReadOnlyList<HelloKey> Pace(int stepsPerCurve = 16)
    {
        var start = Curves[0].From;
        var previous = start;
        double length = 0, time = 0;
        double? heading = null;
        var keys = new List<(double Time, double Length)> { (0, 0) };
        foreach (var curve in Curves)
        {
            for (var step = 1; step <= stepsPerCurve; step++)
            {
                var point = curve.Point((float)step / stepsPerCurve);
                if (point == previous)
                {
                    continue;
                }
                var delta = point - previous;
                var distance = delta.Length();
                var direction = Math.Atan2(delta.Y, delta.X);
                var turn = heading is { } h ? Math.Abs(Math.IEEERemainder(direction - h, 2 * Math.PI)) : 0;
                length += distance;
                time += distance + turn * 9;
                keys.Add((time, length));
                heading = direction;
                previous = point;
            }
        }
        return keys.Select(k => new HelloKey((float)(k.Time / time), (float)(k.Length / length))).ToList();
    }

    /// <summary>
    /// The writing as key frames over the whole writing time, at most <paramref name="maxKeys"/>:
    /// the pen's pace eased in and out as a whole (the Mac's curve 0.3, 0, 0.3, 1), with straight
    /// lines between the keys, as a compositor animates them.
    /// </summary>
    public static IReadOnlyList<HelloKey> Keys(int maxKeys = 240)
    {
        var pace = Pace();
        var every = Math.Max(1, (int)Math.Ceiling((pace.Count - 1) / (double)(maxKeys - 1)));
        var keys = new List<HelloKey>();
        for (var i = 0; i < pace.Count; i += every)
        {
            Add(pace[i]);
        }
        Add(pace[^1]);
        return keys;

        void Add(HelloKey key)
        {
            var time = EaseInverse(key.Time);
            if (keys.Count == 0 || time > keys[^1].Time)
            {
                keys.Add(key with { Time = time });
            }
        }
    }

    /// <summary>
    /// Where in the wall time the eased progress reaches <paramref name="progress"/>, for the
    /// timing curve (0.3, 0, 0.3, 1): its y runs from 0 to 1 without turning back.
    /// </summary>
    public static float EaseInverse(float progress)
    {
        if (progress <= 0)
        {
            return 0;
        }
        if (progress >= 1)
        {
            return 1;
        }
        double low = 0, high = 1;
        for (var i = 0; i < 40; i++)
        {
            var mid = (low + high) / 2;
            if (Bezier(mid, 0, 1) < progress)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }
        return (float)Bezier((low + high) / 2, 0.3, 0.3);
    }

    /// <summary>One coordinate of the timing curve from (0, 0) to (1, 1) at parameter s.</summary>
    private static double Bezier(double s, double p1, double p2)
    {
        var u = 1 - s;
        return 3 * u * u * s * p1 + 3 * u * s * s * p2 + s * s * s;
    }

    private static Vector2[] Points(float[] run)
    {
        var points = new Vector2[run.Length / 2];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new Vector2(run[2 * i], run[2 * i + 1]);
        }
        return points;
    }

    /// <summary>
    /// Bézier curves through the points without overshooting between them (centripetal
    /// Catmull-Rom); the ends go on in the direction of their neighbors.
    /// </summary>
    private static IEnumerable<HelloCurve> Smooth(Vector2[] points)
    {
        if (points.Length < 2)
        {
            yield break;
        }
        var padded = new Vector2[points.Length + 2];
        padded[0] = 2 * points[0] - points[1];
        points.CopyTo(padded, 1);
        padded[^1] = 2 * points[^1] - points[^2];
        for (var i = 1; i < padded.Length - 2; i++)
        {
            var (p0, p1, p2, p3) = (padded[i - 1], padded[i], padded[i + 1], padded[i + 2]);
            var d1 = Vector2.Distance(p0, p1);
            var d2 = Vector2.Distance(p1, p2);
            var d3 = Vector2.Distance(p2, p3);
            var (s1, s2, s3) = (MathF.Sqrt(d1), MathF.Sqrt(d2), MathF.Sqrt(d3));
            var c1 = s1 > 0 ? Blend(d1, p2, -d2, p0, 2 * d1 + 3 * s1 * s2 + d2, p1) : p1;
            var c2 = s3 > 0 ? Blend(d3, p1, -d2, p3, 2 * d3 + 3 * s3 * s2 + d2, p2) : p2;
            yield return new HelloCurve(p1, c1, c2, p2);
        }
    }

    private static Vector2 Blend(float wa, Vector2 a, float wb, Vector2 b, float wc, Vector2 c) =>
        (wa * a + wb * b + wc * c) / (wa + wb + wc);
}
