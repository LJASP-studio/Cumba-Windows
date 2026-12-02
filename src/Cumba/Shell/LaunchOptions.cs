namespace Cumba.Shell;

/// <summary>
/// Developer flags, for testing and screenshots: --lang tr, --data &lt;folder&gt;,
/// --settings [page], --pin (opens and pins the panel); for start-up tests --slow-start
/// &lt;seconds&gt; and --fail-start; for machines without them --fake-battery &lt;percent&gt;
/// (on battery) and --fake-brightness (a change every few seconds); for screenshots
/// --hold-levels (volume and brightness stay 8 seconds) and --fake-privacy (camera and
/// microphone shown in use, without touching either); for the internet widgets without
/// the internet --fake-location &lt;lat,lon&gt;, --fake-calendar and --fake-lyrics, and for the
/// To-dos and Notes widgets without an account --fake-microsoft (sample lists and pages in memory).
/// </summary>
internal sealed record LaunchOptions
{
    public string? Language { get; init; }
    public string? DataFolder { get; init; }
    public bool OpensSettings { get; init; }
    public string? SettingsPage { get; init; }
    public bool Pins { get; init; }
    public double SlowStart { get; init; }
    public bool FailsStart { get; init; }
    public int? FakeBattery { get; init; }
    public bool FakeBrightness { get; init; }
    public bool HoldsLevels { get; init; }
    public bool FakePrivacy { get; init; }
    /// <summary>A "minute" of the timers, Pomodoro and Keep Awake lasts a second (VM tests).</summary>
    public bool ShortTimers { get; init; }
    /// <summary>No sound when a timer or round ends (VM tests).</summary>
    public bool Silent { get; init; }
    /// <summary>Sample agent sessions and requests, without Claude Code or Codex (VM tests).</summary>
    public bool FakeAgents { get; init; }
    /// <summary>With --fake-battery: seconds until a pretend charger is plugged in.</summary>
    public double? FakeChargerAfter { get; init; }
    /// <summary>"lat,lon" standing in for Windows' location (the weather still comes from the internet).</summary>
    public string? FakeLocation { get; init; }
    /// <summary>A sample calendar instead of the user's ICS address.</summary>
    public bool FakeCalendar { get; init; }
    /// <summary>Sample synced lyrics instead of lrclib.net.</summary>
    public bool FakeLyrics { get; init; }
    /// <summary>Sample To Do lists and OneNote pages in memory instead of Microsoft Graph.</summary>
    public bool FakeMicrosoft { get; init; }

    public static LaunchOptions Current { get; private set; } = new();

    public static LaunchOptions Parse(IReadOnlyList<string> args)
    {
        var options = new LaunchOptions();
        for (var i = 0; i < args.Count; i++)
        {
            string? Next() => i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
            options = args[i] switch
            {
                "--lang" => options with { Language = Next() },
                "--data" => options with { DataFolder = Next() },
                "--settings" => options with { OpensSettings = true, SettingsPage = Next() },
                "--pin" => options with { Pins = true },
                "--slow-start" => options with { SlowStart = double.TryParse(Next(), System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? seconds : 5 },
                "--fail-start" => options with { FailsStart = true },
                "--fake-battery" => options with { FakeBattery = int.TryParse(Next(), out var percent) ? percent : 15 },
                "--fake-brightness" => options with { FakeBrightness = true },
                "--hold-levels" => options with { HoldsLevels = true },
                "--fake-privacy" => options with { FakePrivacy = true },
                "--short-timers" => options with { ShortTimers = true },
                "--silent" => options with { Silent = true },
                "--fake-agents" => options with { FakeAgents = true },
                "--fake-charger" => options with { FakeChargerAfter = double.TryParse(Next(), System.Globalization.CultureInfo.InvariantCulture, out var after) ? after : 5 },
                "--fake-location" => options with { FakeLocation = Next() },
                "--fake-calendar" => options with { FakeCalendar = true },
                "--fake-lyrics" => options with { FakeLyrics = true },
                "--fake-microsoft" => options with { FakeMicrosoft = true },
                _ => options,
            };
        }
        Current = options;
        return options;
    }
}
