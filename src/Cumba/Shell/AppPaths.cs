namespace Cumba.Shell;

/// <summary>Where Cumba keeps its files: %LOCALAPPDATA%\Cumba, or the folder given with --data.</summary>
internal static class AppPaths
{
    public static string Data { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cumba");

    public static string Settings => Path.Combine(Data, "settings.json");

    public static string Layout => Path.Combine(Data, "layout.json");

    public static string Themes => Path.Combine(Data, "Themes");

    public static string Logs => Path.Combine(Data, "Logs");

    /// <summary>A file that ships with the app.</summary>
    public static string Asset(string relative) => Path.Combine(AppContext.BaseDirectory, "Assets", relative);

    public static void UseDataFolder(string? folder)
    {
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Data = Path.GetFullPath(folder);
        }
    }
}
