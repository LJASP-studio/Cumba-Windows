using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

public static class CatalogTests
{
    private static ThemeCatalog Make(string? selected = null)
    {
        var next = 0;
        return new ThemeCatalog(ThemeJson.ParseList(TestData.Read("BuiltInThemes.json")), selected, () => $"user-{++next:D8}");
    }

    [Test]
    public static void StartsOnClassicAndFallsBackWhenTheSelectionIsGone()
    {
        Expect.Equal("classic", Make().Current.Id);
        Expect.Equal("classic", Make("user-gone").Current.Id);
        Expect.Equal("sakura", Make("sakura").Current.Id);
    }

    [Test]
    public static void ChangingABuiltInKeepsItsNameAndCanBeUndone()
    {
        var catalog = Make();
        var sakura = catalog.Themes.Single(t => t.Id == "sakura");
        var change = catalog.Update(sakura with { Name = "Renamed", CornerRadius = 10 });
        Expect.True(change is ThemeFileChange.Save { Delay.TotalMilliseconds: 500 });
        var changed = catalog.Themes.Single(t => t.Id == "sakura");
        Expect.Equal("Sakura", changed.Name);
        Expect.Equal(10.0, changed.CornerRadius);
        Expect.True(catalog.IsChanged("sakura"));
        Expect.True(catalog.RestoreDefaults("sakura") is ThemeFileChange.Delete { Id: "sakura" });
        Expect.Equal(sakura, catalog.Themes.Single(t => t.Id == "sakura"));
        Expect.Equal(null, catalog.RestoreDefaults("sakura"));
    }

    [Test]
    public static void BuiltInsCannotBeDeleted()
    {
        var catalog = Make();
        Expect.Equal(null, catalog.Delete("classic"));
        Expect.Equal(9, catalog.Themes.Count);
    }

    [Test]
    public static void NewThemeCopiesAndSelects()
    {
        var catalog = Make("neon-tokyo");
        var (copy, change) = catalog.Duplicate(catalog.Current, "Mine");
        Expect.Equal("user-00000001", copy.Id);
        Expect.Equal("Mine", copy.Name);
        Expect.Equal("user-00000001", catalog.SelectedId);
        Expect.Equal(catalog.BuiltIns.Single(t => t.Id == "neon-tokyo").Accent, copy.Accent);
        Expect.True(change is ThemeFileChange.Save { Delay.Ticks: 0 });
        Expect.Equal(10, catalog.Themes.Count);
    }

    [Test]
    public static void DeletingTheSelectedUserThemeSelectsClassic()
    {
        var catalog = Make();
        var (copy, _) = catalog.Duplicate(catalog.Current, "Mine");
        Expect.True(catalog.Delete(copy.Id) is ThemeFileChange.Delete);
        Expect.Equal("classic", catalog.SelectedId);
        Expect.Equal(9, catalog.Themes.Count);
    }

    [Test]
    public static void ImportGetsANewIdAndTheFileNameWhenNameless()
    {
        var catalog = Make();
        var (imported, _) = catalog.Import(new Theme { Id = "classic", Name = "" }, "Sunset.json");
        Expect.Equal("user-00000001", imported.Id);
        Expect.Equal("Sunset", imported.Name);
        Expect.False(catalog.IsChanged("classic"));
    }

    [Test]
    public static void LoadingSplitsChangedBuiltInsFromUserThemes()
    {
        var catalog = Make();
        catalog.Load([new Theme { Id = "glass", Name = "Whatever", CornerRadius = 5 }, new Theme { Id = "user-a", Name = "A" }]);
        Expect.True(catalog.IsChanged("glass"));
        Expect.Equal("Glass", catalog.Themes.Single(t => t.Id == "glass").Name);
        Expect.Equal("user-a", catalog.Themes.Last().Id);
    }

    [Test]
    public static void ThemeFilesSkipBrokenFilesAndNameThemesByFile()
    {
        var folder = TestData.TempFolder();
        try
        {
            var files = new ThemeFiles(folder);
            files.Save(new Theme { Id = "user-b", Name = "B", Accent = new HexColor(1, 2, 3) });
            File.WriteAllText(Path.Combine(folder, "broken.json"), "{");
            File.WriteAllText(Path.Combine(folder, "renamed.json"), ThemeJson.Write(new Theme { Id = "other", Name = "R" }));
            var skipped = new List<string>();
            var loaded = files.LoadAll((name, _) => skipped.Add(name));
            Expect.SequenceEqual(["renamed", "user-b"], loaded.Select(t => t.Id));
            Expect.SequenceEqual(["broken.json"], skipped);
            Expect.Equal(new HexColor(1, 2, 3), loaded.Single(t => t.Id == "user-b").Accent);
            files.Delete("user-b");
            Expect.False(File.Exists(Path.Combine(folder, "user-b.json")));
            Expect.Throws<ArgumentException>(() => files.Save(new Theme { Id = "..\\evil", Name = "E" }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
