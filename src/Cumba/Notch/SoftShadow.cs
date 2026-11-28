using Microsoft.UI.Composition;
using Windows.UI;

namespace Cumba.Notch;

/// <summary>
/// A blurred shadow as stacked, slightly larger shapes of growing size and falling opacity.
/// Composition's DropShadow drew the whole layer black outside the shape in testing, even at
/// zero opacity, so the notch builds its shadows from plain fills instead.
/// </summary>
internal static class SoftShadow
{
    /// <summary>
    /// How much each stacked shape grows past the edge and how opaque it is, so that together
    /// they follow a Gaussian blur's falloff across the edge.
    /// </summary>
    /// <param name="sigma">The blur's standard deviation (about half the Mac's shadow radius).</param>
    /// <param name="opacity">The shadow's opacity well inside the shape.</param>
    public static (float Expand, float Opacity)[] Bands(double sigma, double opacity, double step)
    {
        // From one sigma inside the edge to just past two and a half outside.
        var inner = -sigma;
        var count = (int)Math.Ceiling((3.5 * sigma) / step);
        var edges = Enumerable.Range(1, count).Select(k => inner + k * step).ToArray();
        var opacities = new double[count];
        var outside = 1.0;
        for (var k = count - 1; k >= 0; k--)
        {
            var from = k == 0 ? inner - step : edges[k - 1];
            var middle = (from + edges[k]) / 2;
            var target = opacity * 0.5 * Erfc(middle / (sigma * Math.Sqrt(2)));
            opacities[k] = Math.Clamp(1 - (1 - target) / outside, 0, 1);
            outside *= 1 - opacities[k];
        }
        return edges.Select((e, k) => ((float)e, (float)opacities[k])).ToArray();
    }

    public static CompositionColorBrush Brush(Compositor compositor, float opacity) =>
        compositor.CreateColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), 0, 0, 0));

    /// <summary>Complementary error function (Abramowitz and Stegun 7.1.26), good to 1e-7.</summary>
    private static double Erfc(double x)
    {
        var z = Math.Abs(x);
        var t = 1 / (1 + 0.3275911 * z);
        var y = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429)))) * Math.Exp(-z * z);
        return x >= 0 ? y : 2 - y;
    }
}
