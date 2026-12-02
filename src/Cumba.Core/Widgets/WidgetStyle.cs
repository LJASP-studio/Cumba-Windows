namespace Cumba.Core.Widgets;

/// <summary>How widgets side by side are set apart, as the Mac's Appearance > Widgets.</summary>
public enum WidgetStyle
{
    /// <summary>A faint line between widgets.</summary>
    Lines,
    /// <summary>Each widget on a card of its own.</summary>
    Cards,
}

public static class WidgetStyles
{
    /// <summary>The settings key, the same as the Mac's.</summary>
    public const string Key = "widgetStyle";

    public static WidgetStyle Parse(string? raw) => raw == "cards" ? WidgetStyle.Cards : WidgetStyle.Lines;

    public static string RawValue(WidgetStyle style) => style == WidgetStyle.Cards ? "cards" : "lines";
}
