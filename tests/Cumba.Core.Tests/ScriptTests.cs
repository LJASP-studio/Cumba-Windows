using System.Text;
using Cumba.Core.Scripts;

namespace Cumba.Core.Tests;

public static class ScriptTests
{
    private const string Token = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static (ScriptAnswer Answer, ScriptActivity? Activity) Send(string json, bool enabled = true, string? token = Token) =>
        ScriptActivity.Answer(enabled, Token, token, Encoding.UTF8.GetBytes(json));

    [Test]
    public static void AnActivityTakesTheMacsDefaults()
    {
        var (answer, activity) = Send("""{ "title": "Build done" }""");
        Expect.Equal(ScriptAnswer.Done, answer);
        Expect.Equal("default", activity?.Id);
        Expect.Equal("terminal", activity?.Symbol);
        Expect.Equal(TimeSpan.FromSeconds(10), activity?.Duration);
        Expect.Equal<double?>(null, activity?.Progress);
        Expect.False(activity!.Remove);
    }

    [Test]
    public static void OffTokenAndBodyAreCheckedInTheMacsOrder()
    {
        Expect.Equal(ScriptAnswer.Off, Send("not json", enabled: false, token: null).Answer);
        Expect.Equal(ScriptAnswer.WrongToken, Send("not json", token: null).Answer);
        Expect.Equal(ScriptAnswer.WrongToken, Send("""{ "title": "x" }""", token: Token.ToUpperInvariant()).Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("not json").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("[1, 2]").Answer);
        // An empty expected token (not made yet) lets nothing in.
        Expect.Equal(ScriptAnswer.WrongToken, ScriptActivity.Answer(true, "", "", Encoding.UTF8.GetBytes("""{ "title": "x" }""")).Answer);
        var big = "{ \"title\": \"" + new string('a', ScriptActivity.MaxBody) + "\" }";
        Expect.Equal(ScriptAnswer.Invalid, Send(big).Answer);
        Expect.Equal(ScriptAnswer.Invalid, ScriptActivity.Answer(true, Token, Token, [0x7B, 0xFF, 0x7D]).Answer);
    }

    [Test]
    public static void WrongTypesAndBadIdsAreRefused()
    {
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "title": 5 }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "title": "x", "progress": "half" }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "title": "x", "remove": "yes" }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "title": "x", "id": "has space" }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "title": "x", "id": "" }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("{ \"title\": \"x\", \"id\": \"" + new string('a', 41) + "\" }").Answer);
        Expect.Equal(ScriptAnswer.Done, Send("{ \"title\": \"x\", \"id\": \"" + new string('a', 40) + "\" }").Answer);
        Expect.Equal(ScriptAnswer.Done, Send("""{ "title": "x", "id": "derleme_1.ön-yüz" }""").Answer);
        // Null is the same as leaving a field out.
        Expect.Equal(ScriptAnswer.Done, Send("""{ "title": "x", "progress": null, "id": null }""").Answer);
    }

    [Test]
    public static void ValuesAreBroughtIntoRangeAndTheTitleIsCut()
    {
        var (_, activity) = Send("""{ "id": "a", "title": "Line\u202Etwo", "progress": 7, "duration": 0 }""");
        Expect.Equal("Line⟨U+202E⟩two", activity?.Title);
        Expect.Equal<double?>(1, activity?.Progress);
        Expect.Equal(TimeSpan.FromSeconds(1), activity?.Duration);
        Expect.Equal(TimeSpan.FromHours(1), Send("""{ "title": "x", "duration": 99999, "progress": -2 }""").Activity?.Duration);
        Expect.Equal<double?>(0, Send("""{ "title": "x", "progress": -2 }""").Activity?.Progress);
        var title = Send("{ \"title\": \"" + new string('b', 80) + "\" }").Activity?.Title;
        Expect.Equal(60, title?.Length);
    }

    [Test]
    public static void AnEmptyTitleIsOnlyAllowedForRemove()
    {
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "id": "a" }""").Answer);
        Expect.Equal(ScriptAnswer.Invalid, Send("""{ "id": "a", "title": "" }""").Answer);
        var (answer, activity) = Send("""{ "id": "a", "remove": true }""");
        Expect.Equal(ScriptAnswer.Done, answer);
        Expect.True(activity!.Remove);
    }

    [Test]
    public static void UnknownSymbolsBecomeTheTerminal()
    {
        Expect.Equal("hammer", ScriptSymbols.Known("hammer"));
        Expect.Equal("hammer", ScriptSymbols.Known("hammer.fill"));
        Expect.Equal("checkmark.circle", ScriptSymbols.Known("checkmark.circle.fill"));
        Expect.Equal("arrow.down.circle", ScriptSymbols.Known("arrow.down.circle.fill"));
        Expect.Equal("star", ScriptSymbols.Known("star.circle"));
        Expect.Equal("terminal", ScriptSymbols.Known("no.such.symbol"));
        Expect.Equal("terminal", ScriptSymbols.Known(new string('a', 61)));
        Expect.Equal("terminal", Send("""{ "title": "x", "symbol": "nope" }""").Activity?.Symbol);
        Expect.Equal(ScriptSymbols.Glyph("terminal"), ScriptSymbols.Glyph("nope"));
    }

    [Test]
    public static void TheCommandLineBuildsTheSameBody()
    {
        var command = ScriptCommand.Parse(["--id", "build", "--title", "Build done", "--symbol", "hammer", "--progress", "0.4", "--duration", "5", "--token", Token]);
        Expect.Equal(Token, command?.Token);
        var activity = ScriptActivity.Parse(command!.Body!.ToJsonString());
        Expect.Equal(new ScriptActivity("build", "Build done", "hammer", 0.4, TimeSpan.FromSeconds(5), false), activity);
        Expect.True(ScriptCommand.Parse(["--id", "build", "--remove"])?.Body?["remove"]?.GetValue<bool>() == true);
        // Without a title or remove, the body comes from the input.
        Expect.Equal(null, ScriptCommand.Parse(["--token", Token])?.Body);
        Expect.Equal(null, ScriptCommand.Parse(["--title"]));
        Expect.Equal(null, ScriptCommand.Parse(["--title", "x", "--progress", "half"]));
        Expect.Equal(null, ScriptCommand.Parse(["--title", "x", "--colour", "red"]));
    }

    [Test]
    public static void TokensAreLongRandomHex()
    {
        var token = ScriptToken.New();
        Expect.Equal(64, token.Length);
        Expect.True(token.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')), token);
        Expect.False(token == ScriptToken.New());
        Expect.True(ScriptToken.Matches(token, token));
        Expect.False(ScriptToken.Matches(null, token));
        Expect.False(ScriptToken.Matches(token[..63], token));
    }

    [Test]
    public static void TheExampleIsAPowerShellLine()
    {
        Expect.Equal(
            "& \"C:\\Tools\\Cumba\\Cumba.exe\" --activity --token " + Token + " --id build --title \"Build done\" --symbol hammer --duration 5",
            ScriptCommand.Example(@"C:\Tools\Cumba\Cumba.exe", Token));
    }
}
