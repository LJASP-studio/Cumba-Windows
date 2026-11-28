using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Notch;
using Cumba.Core.Themes;

namespace Cumba.Core.Settings;

/// <summary>
/// App-wide preferences, saved as <c>settings.json</c>. Names and defaults follow the Mac
/// app's AppSettings; the one Windows default that differs is <see cref="HidesInFullScreen"/>.
/// Reading is tolerant like themes: a missing or bad value keeps its default.
/// </summary>
public sealed record AppSettings
{
    public static readonly (double Min, double Max) OpenDelayRange = (0, 1);
    public static readonly (double Min, double Max) CloseDelayRange = (0, 2);

    /// <summary>While paused the notch stays hidden.</summary>
    public bool IsPaused { get; init; }

    /// <summary>Opens the panel when the pointer rests on the notch; otherwise only a click opens it.</summary>
    public bool OpensOnHover { get; init; } = true;

    /// <summary>Seconds the pointer must rest on the notch before the panel opens.</summary>
    public double OpenDelay { get; init; } = 0.15;

    /// <summary>Seconds after the pointer leaves before the panel closes.</summary>
    public double CloseDelay { get; init; } = 0.4;

    /// <summary>
    /// On by default on Windows (off on the Mac): an always-on-top window over a borderless
    /// full-screen game can get in the way of how it draws.
    /// </summary>
    public bool HidesInFullScreen { get; init; } = true;

    public TabBarStyle TabBarStyle { get; init; } = TabBarStyle.Compact;

    /// <summary>The tab the panel opens on; null opens the tab it was left on.</summary>
    public string? OpeningTab { get; init; }

    /// <summary>The tab the panel was left on.</summary>
    public string? LastTab { get; init; }

    public PanelSize PanelSize { get; init; } = new();

    public string SelectedThemeId { get; init; } = "classic";

    /// <summary>The Settings page open when the window last closed.</summary>
    public string? SettingsPage { get; init; }

    public AppSettings Normalized() => this with
    {
        OpenDelay = PanelSize.Clamp(OpenDelay, OpenDelayRange),
        CloseDelay = PanelSize.Clamp(CloseDelay, CloseDelayRange),
        PanelSize = PanelSize.Normalized(),
    };

    /// <summary>The tab to show when the closed panel opens, given the tabs there are now.</summary>
    public string? TabToOpen(IReadOnlyList<string> tabIds)
    {
        if (OpeningTab is { } opening && tabIds.Contains(opening))
        {
            return opening;
        }
        if (LastTab is { } last && tabIds.Contains(last))
        {
            return last;
        }
        return tabIds.Count > 0 ? tabIds[0] : null;
    }

    public static AppSettings Parse(string? json)
    {
        var d = new AppSettings();
        JsonObject? root;
        try
        {
            root = json is null ? null : JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            root = null;
        }
        if (root is null)
        {
            return d;
        }
        var size = root["panelSize"] as JsonObject;
        var ps = new PanelSize();
        return new AppSettings
        {
            IsPaused = Bool(root, "isPaused") ?? d.IsPaused,
            OpensOnHover = Bool(root, "opensOnHover") ?? d.OpensOnHover,
            OpenDelay = Number(root, "openDelay") ?? d.OpenDelay,
            CloseDelay = Number(root, "closeDelay") ?? d.CloseDelay,
            HidesInFullScreen = Bool(root, "hidesInFullScreen") ?? d.HidesInFullScreen,
            TabBarStyle = ThemeJson.TryEnum<TabBarStyle>(String(root, "tabBarStyle"), out var style) ? style : d.TabBarStyle,
            OpeningTab = String(root, "openingTab"),
            LastTab = String(root, "lastTab"),
            SelectedThemeId = String(root, "selectedThemeID") ?? d.SelectedThemeId,
            SettingsPage = String(root, "settingsPage"),
            PanelSize = size is null ? ps : new PanelSize
            {
                Width = Number(size, "width") ?? ps.Width,
                Height = Number(size, "height") ?? ps.Height,
                IndicatorWidth = Number(size, "indicatorWidth") ?? ps.IndicatorWidth,
                TextScale = Number(size, "textScale") ?? ps.TextScale,
                ClosedWidth = Number(size, "closedWidth") ?? ps.ClosedWidth,
                ClosedHeight = Number(size, "closedHeight") ?? ps.ClosedHeight,
            },
        }.Normalized();
    }

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["closeDelay"] = CloseDelay,
            ["hidesInFullScreen"] = HidesInFullScreen,
            ["isPaused"] = IsPaused,
            ["lastTab"] = LastTab,
            ["openDelay"] = OpenDelay,
            ["openingTab"] = OpeningTab,
            ["opensOnHover"] = OpensOnHover,
            ["panelSize"] = new JsonObject
            {
                ["closedHeight"] = PanelSize.ClosedHeight,
                ["closedWidth"] = PanelSize.ClosedWidth,
                ["height"] = PanelSize.Height,
                ["indicatorWidth"] = PanelSize.IndicatorWidth,
                ["textScale"] = PanelSize.TextScale,
                ["width"] = PanelSize.Width,
            },
            ["selectedThemeID"] = SelectedThemeId,
            ["settingsPage"] = SettingsPage,
            ["tabBarStyle"] = ThemeJson.RawValue(TabBarStyle),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string? String(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool? Bool(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static double? Number(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var n) ? n : null;
}
