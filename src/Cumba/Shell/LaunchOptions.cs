namespace Cumba.Shell;

/// <summary>
/// Developer flags, for testing and screenshots: --lang tr, --data &lt;folder&gt;,
/// --settings [page], --pin (opens and pins the panel); for start-up tests --slow-start
/// &lt;seconds&gt; and --fail-start.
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
                _ => options,
            };
        }
        Current = options;
        return options;
    }
}
