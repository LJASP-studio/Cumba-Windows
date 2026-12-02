using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;

namespace Cumba.Core.Scripts;

/// <summary>
/// What Cumba answers a script, as the Mac's HTTP statuses. It is also the exit code of
/// <c>Cumba.exe --activity</c>.
/// </summary>
public enum ScriptAnswer
{
    /// <summary>Shown, renewed or removed (the Mac's 204), or Cumba isn't running.</summary>
    Done = 0,
    /// <summary>The request isn't valid (400).</summary>
    Invalid = 2,
    /// <summary>The token is missing or wrong (401).</summary>
    WrongToken = 3,
    /// <summary>Scripts are off in Settings > Connections (404).</summary>
    Off = 4,
}

/// <summary>
/// A script's activity beside the closed notch, by the Mac's rules: a symbol and a short text,
/// or a progress bar, for a while. Activities are text only; nothing in them can be clicked.
/// </summary>
/// <param name="Id">Posting the same id again replaces the activity and starts its time again.</param>
/// <param name="Progress">0 to 1; with it the notch shows a bar instead of the title.</param>
public sealed record ScriptActivity(string Id, string Title, string Symbol, double? Progress, TimeSpan Duration, bool Remove)
{
    public const int MaxBody = 4096;
    public const int MaxId = 40;
    public const int MaxTitle = 60;
    public const string DefaultId = "default";
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(1);

    /// <summary>
    /// The Mac's request body: id, title, symbol, progress, duration (seconds) and remove.
    /// Null when it isn't valid: not a JSON object, a field of the wrong type, a bad id, or an
    /// empty title without remove. A long title is cut, progress and duration are brought into
    /// range, and an unknown symbol becomes the terminal, as on the Mac.
    /// </summary>
    public static ScriptActivity? Parse(string json)
    {
        JsonObject? body;
        try
        {
            body = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
        if (body is null
            || !Read(body, "id", JsonValueKind.String, out var idNode)
            || !Read(body, "title", JsonValueKind.String, out var titleNode)
            || !Read(body, "symbol", JsonValueKind.String, out var symbolNode)
            || !Read(body, "progress", JsonValueKind.Number, out var progressNode)
            || !Read(body, "duration", JsonValueKind.Number, out var durationNode)
            || !ReadFlag(body, "remove", out var remove))
        {
            return null;
        }
        var id = idNode?.GetValue<string>() ?? DefaultId;
        if (!IsValidId(id))
        {
            return null;
        }
        var title = Graphemes.Prefix(new SafeText(titleNode?.GetValue<string>() ?? "").Text, MaxTitle);
        if (title.Length == 0 && !remove)
        {
            return null;
        }
        double? progress = progressNode is null ? null : Math.Clamp(progressNode.GetValue<double>(), 0, 1);
        var seconds = durationNode?.GetValue<double>() ?? DefaultDuration.TotalSeconds;
        var duration = TimeSpan.FromSeconds(Math.Clamp(seconds, MinDuration.TotalSeconds, MaxDuration.TotalSeconds));
        return new ScriptActivity(id, title, ScriptSymbols.Known(symbolNode?.GetValue<string>()), progress, duration, remove);
    }

    /// <summary>1 to 40 letters, digits, marks, dots, underscores or hyphens.</summary>
    public static bool IsValidId(string id)
    {
        var count = 0;
        foreach (var rune in id.EnumerateRunes())
        {
            count++;
            var category = Rune.GetUnicodeCategory(rune);
            var allowed = Rune.IsLetterOrDigit(rune) || Rune.IsNumber(rune)
                || category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
                || rune.Value is '.' or '_' or '-';
            if (!allowed || count > MaxId)
            {
                return false;
            }
        }
        return count > 0;
    }

    /// <summary>
    /// What Cumba does with a request, in the Mac's order: scripts off, then the token, then
    /// the body. Only <see cref="ScriptAnswer.Done"/> comes with an activity.
    /// </summary>
    public static (ScriptAnswer Answer, ScriptActivity? Activity) Answer(bool enabled, string? expectedToken, string? givenToken, byte[] body)
    {
        if (!enabled)
        {
            return (ScriptAnswer.Off, null);
        }
        if (!ScriptToken.Matches(givenToken, expectedToken))
        {
            return (ScriptAnswer.WrongToken, null);
        }
        if (body.Length > MaxBody)
        {
            return (ScriptAnswer.Invalid, null);
        }
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return (ScriptAnswer.Invalid, null);
        }
        return Parse(text) is { } activity ? (ScriptAnswer.Done, activity) : (ScriptAnswer.Invalid, null);
    }

    /// <summary>True when the field is missing, null or of the kind asked for.</summary>
    private static bool Read(JsonObject body, string name, JsonValueKind kind, out JsonValue? value)
    {
        value = null;
        if (body[name] is null)
        {
            return true;
        }
        if (body[name] is JsonValue v && v.GetValueKind() == kind)
        {
            value = v;
            return true;
        }
        return false;
    }

    private static bool ReadFlag(JsonObject body, string name, out bool flag)
    {
        flag = false;
        switch (body[name])
        {
            case null:
                return true;
            case JsonValue v when v.GetValueKind() is JsonValueKind.True or JsonValueKind.False:
                flag = v.GetValue<bool>();
                return true;
            default:
                return false;
        }
    }
}
