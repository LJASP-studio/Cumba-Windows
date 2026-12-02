using Cumba.Core.Shortcuts;

namespace Cumba.Core.Tests;

public static class ShortcutsTests
{
    [Test]
    public static void OnlyFullPathsAndWebAddressesRun()
    {
        Expect.True(ShortcutFavorites.IsRunnable(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Notepad.lnk"));
        Expect.True(ShortcutFavorites.IsRunnable(@"\\server\share\Plans"));
        Expect.True(ShortcutFavorites.IsRunnable("https://example.com/a?b=1"));
        Expect.False(ShortcutFavorites.IsRunnable("notepad.exe"));
        Expect.False(ShortcutFavorites.IsRunnable("cmd /c del x"));
        Expect.False(ShortcutFavorites.IsRunnable("file:///C:/Windows/win.ini"));
        Expect.False(ShortcutFavorites.IsRunnable("ms-settings:privacy"));
        Expect.False(ShortcutFavorites.IsRunnable("C:\\a\nb.exe"));
        Expect.False(ShortcutFavorites.IsRunnable(""));
    }

    [Test]
    public static void HoldsSixFavoritesEachOnce()
    {
        IReadOnlyList<string> list = [];
        for (var i = 0; i < 8; i++)
        {
            list = ShortcutFavorites.Add(list, $@"C:\Apps\{i}.lnk");
        }
        Expect.Equal(ShortcutFavorites.MaxFavorites, list.Count);
        Expect.Equal(6, ShortcutFavorites.Add(list, "https://example.com").Count);
        var two = ShortcutFavorites.Add(ShortcutFavorites.Add([], @"C:\Apps\x.lnk"), @"c:\apps\X.LNK");
        Expect.Equal(1, two.Count);
        Expect.Equal(0, ShortcutFavorites.Remove(two, @"C:\APPS\x.lnk").Count);
        Expect.SequenceEqual(["https://example.com/", @"C:\a.txt"],
            ShortcutFavorites.Clean(["https://example.com/", "bad", @"C:\a.txt", @"c:\A.TXT"]));
    }

    [Test]
    public static void TypedWebAddressesBecomeHttps()
    {
        Expect.Equal("https://example.com/", ShortcutFavorites.WebAddress(" example.com "));
        Expect.Equal("http://example.com/docs", ShortcutFavorites.WebAddress("http://example.com/docs"));
        Expect.Equal<string?>(null, ShortcutFavorites.WebAddress("not an address"));
        Expect.Equal<string?>(null, ShortcutFavorites.WebAddress("localhost"));
        Expect.Equal<string?>(null, ShortcutFavorites.WebAddress("javascript:alert(1)"));
        Expect.Equal<string?>(null, ShortcutFavorites.WebAddress(""));
    }

    [Test]
    public static void NamesAreTheAppTheFileOrTheSite()
    {
        Expect.Equal("Notepad", ShortcutFavorites.DisplayName(@"C:\Start Menu\Programs\Notepad.lnk"));
        Expect.Equal("spotify", ShortcutFavorites.DisplayName(@"C:\Users\me\AppData\Roaming\Spotify\spotify.exe"));
        Expect.Equal("Plan.docx", ShortcutFavorites.DisplayName(@"C:\Users\me\Documents\Plan.docx"));
        Expect.Equal("Documents", ShortcutFavorites.DisplayName(@"C:\Users\me\Documents\"));
        Expect.Equal("D:", ShortcutFavorites.DisplayName(@"D:\"));
        Expect.Equal("example.com", ShortcutFavorites.DisplayName("https://www.example.com/a"));
    }

    [Test]
    public static void FlowsRunByTheirRunAddress()
    {
        Expect.True(ShortcutFavorites.IsRunnable("ms-powerautomate:/console/flow/run?workflowName=Daily%20report"));
        Expect.True(ShortcutFavorites.IsRunnable("ms-powerautomate:/console/flow/run?environmentid=a1&workflowid=b2&source=Other"));
        Expect.False(ShortcutFavorites.IsRunnable("ms-powerautomate:/console/flow/run"));
        Expect.False(ShortcutFavorites.IsRunnable("ms-powerautomate:/console/flow/edit?workflowName=x"));
        Expect.False(ShortcutFavorites.IsRunnable("ms-powerautomate:/console/flow/run?workflowName=a b"));
        Expect.Equal("ms-powerautomate:/console/flow/run?workflowName=Daily%20report",
            ShortcutFavorites.WebAddress(" ms-powerautomate:/console/flow/run?workflowName=Daily report "));
        Expect.Equal<string?>(null, ShortcutFavorites.WebAddress("ms-powerautomate:/console/settings"));
        Expect.Equal("Daily report", ShortcutFavorites.DisplayName("ms-powerautomate:/console/flow/run?workflowName=Daily%20report"));
        Expect.Equal("Power Automate", ShortcutFavorites.DisplayName("ms-powerautomate:/console/flow/run?workflowid=b2"));
    }

    [Test]
    public static void StartMenuAppsKeepTheirNames()
    {
        const string calculator = @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        const string notepad = @"shell:AppsFolder\{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe";
        Expect.True(ShortcutFavorites.IsRunnable(calculator));
        Expect.True(ShortcutFavorites.IsRunnable(notepad));
        Expect.False(ShortcutFavorites.IsRunnable(@"shell:AppsFolder\"));
        Expect.False(ShortcutFavorites.IsRunnable(@"shell:AppsFolder\a"" b"));
        Expect.False(ShortcutFavorites.IsRunnable(@"shell:Startup"));
        var names = ShortcutFavorites.ReadNames(new System.Text.Json.Nodes.JsonObject { [calculator] = "Calculator", ["C:\\x"] = "no", [notepad] = 3 });
        Expect.Equal(1, names.Count);
        Expect.Equal("Calculator", ShortcutFavorites.DisplayName(calculator, names));
        Expect.Equal("notepad", ShortcutFavorites.DisplayName(notepad, names));
        Expect.Equal("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", ShortcutFavorites.DisplayName(calculator));
        var saved = ShortcutFavorites.WriteNames([notepad, "https://example.com/"], new Dictionary<string, string> { [calculator] = "Calculator", [notepad] = "Notepad" });
        Expect.Equal(1, saved.Count);
        Expect.Equal("Notepad", (string?)saved[notepad]);
    }
}
