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

    /// <summary>Set once the first-start greeting (open notch and a notice) has been shown.</summary>
    public bool HasSeenWelcome { get; init; }

    /// <summary>Shows the level beside the notch when the volume changes.</summary>
    public bool ShowsVolumeChanges { get; init; } = true;

    /// <summary>
    /// Cumba takes the volume keys and sets the volume itself, so only the notch shows the
    /// change (the Mac's key; off by default, and only while volume changes show).
    /// </summary>
    public bool ReplacesVolumeIndicator { get; init; }

    /// <summary>Shows the level beside the notch when the built-in display's brightness changes.</summary>
    public bool ShowsBrightnessChanges { get; init; } = true;

    /// <summary>Shows the battery beside the notch while it's low and the charger isn't plugged in.</summary>
    public bool ShowsLowBattery { get; init; } = true;

    /// <summary>Shows a dot while any app uses a microphone or a camera.</summary>
    public bool ShowsPrivacyIndicators { get; init; }

    /// <summary>Media sources turned off in Settings (raw names, e.g. "browser").</summary>
    public ValueList<string> DisabledMediaSources { get; init; } = ValueList<string>.Empty;

    /// <summary>
    /// Every other key in settings.json, kept as it was: widget and agent settings use
    /// dotted keys here (e.g. "weather.city"), read with <see cref="GetFlag"/> and the like and
    /// changed with <see cref="WithValue"/>. Never changed in place.
    /// </summary>
    public JsonBag Extra { get; init; } = JsonBag.Empty;

    public bool GetFlag(string key, bool fallback) =>
        Extra[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;

    public double GetNumber(string key, double fallback) =>
        Extra[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var n) ? n : fallback;

    public string? GetText(string key) =>
        Extra[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public IReadOnlyList<string> GetList(string key) =>
        Extra[key] is JsonArray list
            ? list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList()
            : [];

    /// <summary>The raw value, for settings with their own shape (a list of objects).</summary>
    public JsonNode? GetNode(string key) => Extra[key]?.DeepClone();

    /// <summary>A copy with one extra key set; null removes it.</summary>
    public AppSettings WithValue(string key, JsonNode? value) => this with { Extra = Extra.With(key, value) };

    public AppSettings WithValue(string key, bool value) => WithValue(key, JsonValue.Create(value));

    public AppSettings WithValue(string key, double value) => WithValue(key, JsonValue.Create(value));

    public AppSettings WithValue(string key, string? value) => WithValue(key, value is null ? null : JsonValue.Create(value));

    public AppSettings WithValue(string key, IEnumerable<string> values) =>
        WithValue(key, new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray()));

    /// <summary>Keys this record names itself; everything else goes to <see cref="Extra"/>.</summary>
    private static readonly HashSet<string> KnownKeys =
    [
        "closeDelay", "hasSeenWelcome", "hidesInFullScreen", "isPaused", "lastTab", "media.disabledSources",
        "openDelay", "openingTab", "opensOnHover", "panelSize", "replacesVolumeIndicator", "selectedThemeID", "settingsPage",
        "showsBrightnessChanges", "showsLowBattery", "showsPrivacyIndicators", "showsVolumeChanges", "tabBarStyle",
    ];

    public AppSettings Normalized() => this with
    {
        OpenDelay = PanelSize.Clamp(OpenDelay, OpenDelayRange),
        CloseDelay = PanelSize.Clamp(CloseDelay, CloseDelayRange),
        PanelSize = PanelSize.Normalized(),
    };

    /// <summary>While Claude Code or Codex works, the panel opens on the agents' tab (the Mac's key, on by default).</summary>
    public const string OpensAgentTabKey = "opensAgentTab";

    /// <summary>
    /// The tab to show when the closed panel opens: the one with the AI Agents widget while
    /// an agent works (if wanted), else the chosen or last one.
    /// </summary>
    public string? TabToOpen(IReadOnlyList<Layout.PanelTab> tabs, bool agentWorks)
    {
        if (agentWorks && GetFlag(OpensAgentTabKey, true)
            && tabs.FirstOrDefault(t => t.Widgets.Contains("claude-code")) is { } agents)
        {
            return agents.Id;
        }
        return TabToOpen(tabs.Select(t => t.Id).ToList());
    }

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
            HasSeenWelcome = Bool(root, "hasSeenWelcome") ?? d.HasSeenWelcome,
            ShowsVolumeChanges = Bool(root, "showsVolumeChanges") ?? d.ShowsVolumeChanges,
            ReplacesVolumeIndicator = Bool(root, "replacesVolumeIndicator") ?? d.ReplacesVolumeIndicator,
            ShowsBrightnessChanges = Bool(root, "showsBrightnessChanges") ?? d.ShowsBrightnessChanges,
            ShowsLowBattery = Bool(root, "showsLowBattery") ?? d.ShowsLowBattery,
            ShowsPrivacyIndicators = Bool(root, "showsPrivacyIndicators") ?? d.ShowsPrivacyIndicators,
            DisabledMediaSources = Strings(root, "media.disabledSources"),
            Extra = JsonBag.From(root.Where(p => !KnownKeys.Contains(p.Key))),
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
            ["hasSeenWelcome"] = HasSeenWelcome,
            ["hidesInFullScreen"] = HidesInFullScreen,
            ["isPaused"] = IsPaused,
            ["lastTab"] = LastTab,
            ["media.disabledSources"] = new JsonArray(DisabledMediaSources.Select(k => (JsonNode?)JsonValue.Create(k)).ToArray()),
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
            ["replacesVolumeIndicator"] = ReplacesVolumeIndicator,
            ["selectedThemeID"] = SelectedThemeId,
            ["settingsPage"] = SettingsPage,
            ["showsBrightnessChanges"] = ShowsBrightnessChanges,
            ["showsLowBattery"] = ShowsLowBattery,
            ["showsPrivacyIndicators"] = ShowsPrivacyIndicators,
            ["showsVolumeChanges"] = ShowsVolumeChanges,
            ["tabBarStyle"] = ThemeJson.RawValue(TabBarStyle),
        };
        foreach (var (key, value) in Extra.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!KnownKeys.Contains(key))
            {
                root[key] = value?.DeepClone();
            }
        }
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string? String(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static ValueList<string> Strings(JsonObject obj, string key) =>
        obj[key] is JsonArray list
            ? list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList()
            : ValueList<string>.Empty;

    private static bool? Bool(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static double? Number(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var n) ? n : null;
}
