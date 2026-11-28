namespace Cumba.Core.Themes;

/// <summary>A file change the catalog asks for; the app runs it off the UI thread.</summary>
public abstract record ThemeFileChange
{
    /// <summary>Save soon; edits arrive in bursts while a slider moves.</summary>
    public sealed record Save(Theme Theme, TimeSpan Delay) : ThemeFileChange;

    public sealed record Delete(string Id) : ThemeFileChange;
}

/// <summary>
/// Built-in and user themes and which one is selected, with the Mac app's rules (SPEC § 10):
/// built-in themes keep their names and can't be deleted, but can be changed; the change is
/// saved under the built-in's id and "Restore Defaults" takes it back. "New Theme…" copies the
/// selected theme under a name the user gives. No I/O here: every method returns the file
/// changes to make.
/// </summary>
public sealed class ThemeCatalog
{
    public static readonly TimeSpan EditSaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly List<Theme> userThemes = [];
    private readonly Dictionary<string, Theme> changedBuiltIns = [];
    private readonly Func<string> newId;

    public ThemeCatalog(IReadOnlyList<Theme> builtIns, string? selectedId = null, Func<string>? newId = null)
    {
        if (builtIns.Count == 0)
        {
            throw new ArgumentException("At least one built-in theme is needed.", nameof(builtIns));
        }
        BuiltIns = builtIns;
        SelectedId = selectedId ?? builtIns[0].Id;
        this.newId = newId ?? (() => "user-" + Guid.NewGuid().ToString("N")[..8]);
    }

    public IReadOnlyList<Theme> BuiltIns { get; }

    public string SelectedId { get; private set; }

    /// <summary>Built-ins first (with the user's changes), then the user's own, in order.</summary>
    public IReadOnlyList<Theme> Themes =>
        BuiltIns.Select(t => changedBuiltIns.GetValueOrDefault(t.Id, t)).Concat(userThemes).ToList();

    /// <summary>The selected theme, or the first built-in if it is gone.</summary>
    public Theme Current => Themes.FirstOrDefault(t => t.Id == SelectedId) ?? Themes[0];

    public bool IsBuiltIn(string id) => BuiltIns.Any(t => t.Id == id);

    /// <summary>Whether a built-in theme has the user's changes.</summary>
    public bool IsChanged(string id) => changedBuiltIns.ContainsKey(id);

    /// <summary>Takes in themes read from the themes folder: changed built-ins and user themes.</summary>
    public void Load(IEnumerable<Theme> saved)
    {
        userThemes.Clear();
        changedBuiltIns.Clear();
        foreach (var theme in saved)
        {
            var builtIn = BuiltIns.FirstOrDefault(t => t.Id == theme.Id);
            if (builtIn is not null)
            {
                changedBuiltIns.TryAdd(theme.Id, theme with { Name = builtIn.Name });
            }
            else if (userThemes.All(t => t.Id != theme.Id))
            {
                userThemes.Add(theme);
            }
        }
    }

    public void Select(string id)
    {
        SelectedId = id;
    }

    /// <summary>Copies a theme into a new, editable user theme and selects it.</summary>
    public (Theme Theme, ThemeFileChange Change) Duplicate(Theme theme, string name)
    {
        var copy = theme with { Id = newId(), Name = name };
        userThemes.Add(copy);
        Select(copy.Id);
        return (copy, new ThemeFileChange.Save(copy, TimeSpan.Zero));
    }

    /// <summary>Applies an edit right away (the panel previews it live) and saves it shortly after.</summary>
    public ThemeFileChange? Update(Theme theme)
    {
        var normalized = theme.Normalized();
        var builtIn = BuiltIns.FirstOrDefault(t => t.Id == theme.Id);
        if (builtIn is not null)
        {
            var changed = normalized with { Name = builtIn.Name };
            changedBuiltIns[theme.Id] = changed;
            return new ThemeFileChange.Save(changed, EditSaveDelay);
        }
        var index = userThemes.FindIndex(t => t.Id == theme.Id);
        if (index < 0)
        {
            return null;
        }
        userThemes[index] = normalized;
        return new ThemeFileChange.Save(normalized, EditSaveDelay);
    }

    /// <summary>Takes back the user's changes to a built-in theme.</summary>
    public ThemeFileChange? RestoreDefaults(string id) =>
        changedBuiltIns.Remove(id) ? new ThemeFileChange.Delete(id) : null;

    public ThemeFileChange? Delete(string id)
    {
        if (IsBuiltIn(id) || userThemes.RemoveAll(t => t.Id == id) == 0)
        {
            return null;
        }
        if (SelectedId == id)
        {
            Select(BuiltIns[0].Id);
        }
        return new ThemeFileChange.Delete(id);
    }

    /// <summary>Adds a theme read from a file as a new user theme and selects it.</summary>
    public (Theme Theme, ThemeFileChange Change) Import(Theme theme, string fileName)
    {
        var name = theme.Name.Length > 0 ? theme.Name : Path.GetFileNameWithoutExtension(fileName);
        var imported = theme with { Id = newId(), Name = name };
        userThemes.Add(imported);
        Select(imported.Id);
        return (imported, new ThemeFileChange.Save(imported, TimeSpan.Zero));
    }
}
