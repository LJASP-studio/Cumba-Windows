using Cumba.Core.Layout;
using Cumba.Core.Localization;
using Cumba.Core.Settings;
using Cumba.Core.Themes;

namespace Cumba.Shell;

[Flags]
internal enum ModelChange
{
    None = 0,
    Theme = 1,
    PanelSize = 2,
    Tabs = 4,
    Behavior = 8,
    Paused = 16,
    Look = 32,
    Preview = 64,
    /// <summary>An indicator or media source switch.</summary>
    Indicators = 128,
    /// <summary>A widget's or an agent's own setting (AppSettings.Extra).</summary>
    Widgets = 256,
}

/// <summary>What the Appearance page asks the notch to show while you change it.</summary>
internal enum PanelPreview
{
    None,
    /// <summary>The panel stays open and pinned, so every change shows live.</summary>
    Open,
    /// <summary>The closed notch, while its size sliders are dragged.</summary>
    Closed,
    /// <summary>The notch with a sample volume level beside it, for its width and color.</summary>
    Peek,
}

/// <summary>
/// Everything the notch and Settings share: settings, tabs, themes, strings and the Windows
/// look. Lives on the UI thread; every change is saved off it and announced with
/// <see cref="Changed"/>.
/// </summary>
internal sealed class AppModel(
    Localizer strings, AppSettings settings, TabLayout layout, ThemeCatalog themes, SystemLook look,
    PalmShapes palms, FileWriter files)
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    public Localizer Strings { get; } = strings;
    public AppSettings Settings { get; private set; } = settings;
    public TabLayout Layout { get; private set; } = layout;
    public ThemeCatalog Themes { get; } = themes;
    public SystemLook Look { get; private set; } = look;
    public PalmShapes Palms { get; } = palms;
    public PanelPreview Preview { get; private set; }

    /// <summary>Size units a tab holds on the notch's screen (the Mac's rule); the notch sets it.</summary>
    public int TabCapacity { get; set; } = Core.Widgets.WidgetCatalog.UnitsPerTab;

    public Theme Theme => Themes.Current;

    public event Action<ModelChange>? Changed;

    public void Update(Func<AppSettings, AppSettings> change, ModelChange what)
    {
        if (Store(change))
        {
            Changed?.Invoke(what);
        }
    }

    /// <summary>Keeps and saves new settings; false when nothing changed.</summary>
    private bool Store(Func<AppSettings, AppSettings> change)
    {
        var next = change(Settings).Normalized();
        if (next == Settings)
        {
            return false;
        }
        Settings = next;
        files.Write(AppPaths.Settings, next.ToJson(), SaveDelay);
        return true;
    }

    public void SetLayout(TabLayout next)
    {
        Layout = next;
        files.Write(AppPaths.Layout, next.ToJson(), SaveDelay);
        Changed?.Invoke(ModelChange.Tabs);
    }

    public void SelectTheme(string id)
    {
        Themes.Select(id);
        Store(s => s with { SelectedThemeId = id });
        Changed?.Invoke(ModelChange.Theme);
    }

    /// <summary>Applies a theme edit at once; the file follows a moment later.</summary>
    public void EditTheme(Theme theme) => Apply(Themes.Update(theme));

    public void Apply(ThemeFileChange? change)
    {
        switch (change)
        {
            case ThemeFileChange.Save save:
                files.Write(ThemePath(save.Theme.Id), ThemeJson.Write(save.Theme), save.Delay);
                break;
            case ThemeFileChange.Delete delete:
                files.Delete(ThemePath(delete.Id));
                break;
        }
        Store(s => s with { SelectedThemeId = Themes.SelectedId });
        Changed?.Invoke(ModelChange.Theme);
    }

    public void SetLook(SystemLook next)
    {
        if (next == Look)
        {
            return;
        }
        Look = next;
        Changed?.Invoke(ModelChange.Look);
    }

    public void SetPreview(PanelPreview next)
    {
        if (next == Preview)
        {
            return;
        }
        Preview = next;
        Changed?.Invoke(ModelChange.Preview);
    }

    /// <summary>A built-in theme's name in the app's language; the user's own as written.</summary>
    public string ThemeName(Theme theme)
    {
        if (Themes.IsBuiltIn(theme.Id))
        {
            return Strings[theme.Name];
        }
        return theme.Name.Length > 0 ? theme.Name : Strings["Untitled Theme"];
    }

    public void Flush() => files.Flush();

    /// <summary>The app's file writer, for widgets that keep files of their own (written off the UI thread, flushed at quit).</summary>
    public FileWriter Files => files;

    private static string ThemePath(string id) => Path.Combine(AppPaths.Themes, id + ".json");
}
