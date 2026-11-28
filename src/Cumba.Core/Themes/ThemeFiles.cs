namespace Cumba.Core.Themes;

/// <summary>
/// Reads and writes user themes as JSON files, one per theme, named by its id. Every method
/// does file I/O, so the app calls them off the UI thread.
/// </summary>
public sealed class ThemeFiles(string directory)
{
    public string Directory { get; } = directory;

    /// <summary>Loads every readable theme. Broken files are skipped and reported, never fatal.</summary>
    public IReadOnlyList<Theme> LoadAll(Action<string, Exception>? skipped = null)
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return [];
        }
        var themes = new List<Theme>();
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                // The file name is the id; it wins over whatever the file says.
                var theme = Read(path) with { Id = Path.GetFileNameWithoutExtension(path) };
                themes.Add(theme);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ThemeFormatException)
            {
                skipped?.Invoke(Path.GetFileName(path), e);
            }
        }
        return themes;
    }

    public static Theme Read(string path) => ThemeJson.Parse(File.ReadAllText(path));

    public void Save(Theme theme)
    {
        System.IO.Directory.CreateDirectory(Directory);
        Write(theme, PathFor(theme.Id));
    }

    public void Delete(string id)
    {
        var path = PathFor(id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>Writes through a temporary file, so a crash never leaves half a theme behind.</summary>
    public static void Write(Theme theme, string path)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, ThemeJson.Write(theme));
        File.Move(temporary, path, overwrite: true);
    }

    private string PathFor(string id)
    {
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(".."))
        {
            throw new ArgumentException("Not a valid theme id.", nameof(id));
        }
        return Path.Combine(Directory, id + ".json");
    }
}
