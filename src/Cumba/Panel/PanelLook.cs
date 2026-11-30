using Cumba.Core.Themes;
using Cumba.Notch;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Cumba.NotchPanel;

/// <summary>Brushes, font and text sizes of the panel for the current theme and panel size.</summary>
internal sealed class PanelLook
{
    /// <summary>The Mac's text style sizes (caption 10 pt, callout 12, body 13, title 3 15), times the panel's text size.</summary>
    public const double Caption = 10;
    public const double Callout = 12;
    public const double Body = 13;
    public const double Title3 = 15;

    public PanelLook(Theme theme, PanelSize size, bool reduceTransparency)
    {
        Theme = theme;
        TextScale = size.TextScale;
        Foreground = new SolidColorBrush(theme.Foreground.ToColor());
        Secondary = new SolidColorBrush(theme.Secondary.ToColor());
        Accent = new SolidColorBrush(theme.Accent.ToColor());
        Font = FontFor(theme.FontDesign);
        var fill = ThemeLook.Fill(theme, reduceTransparency);
        BarFill = theme.Material == ThemeMaterial.Solid ? theme.Background.ToColor() : fill.Top.ToColor();
    }

    public Theme Theme { get; }
    public double TextScale { get; }
    public SolidColorBrush Foreground { get; }
    public SolidColorBrush Secondary { get; }
    public SolidColorBrush Accent { get; }
    public FontFamily? Font { get; }

    /// <summary>The floating tab bar's capsule, in the panel's material.</summary>
    public Color BarFill { get; }

    public static readonly SolidColorBrush Clear = new(Colors.Transparent);

    public double Size(double points) => Math.Round(points * TextScale);

    public static SolidColorBrush White(double opacity) => new(Color.FromArgb((byte)Math.Round(opacity * 255), 255, 255, 255));

    /// <summary>Segoe UI Variable, Nunito (bundled) for rounded, Cascadia Mono and Sitka with fallbacks.</summary>
    public static FontFamily? FontFor(ThemeFontDesign design) => design switch
    {
        ThemeFontDesign.Rounded => new FontFamily("ms-appx:///Assets/Fonts/Nunito.ttf#Nunito"),
        ThemeFontDesign.Monospaced => new FontFamily("Cascadia Mono, Consolas"),
        ThemeFontDesign.Serif => new FontFamily("Sitka Text, Georgia"),
        _ => null,
    };
}
