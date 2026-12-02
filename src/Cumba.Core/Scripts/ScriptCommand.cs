using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Cumba.Core.Scripts;

/// <summary>The scripts' own token, as on the Mac: 32 random bytes as 64 lowercase hex characters.</summary>
public static class ScriptToken
{
    public const string EnvironmentVariable = "CUMBA_SCRIPT_TOKEN";

    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>Compared in constant time; an empty expected token never matches.</summary>
    public static bool Matches(string? given, string? expected)
    {
        if (string.IsNullOrEmpty(expected) || given is null)
        {
            return false;
        }
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
    }
}

/// <summary>
/// <c>Cumba.exe --activity</c>'s arguments: --id, --title, --symbol, --progress, --duration
/// (seconds), --remove and --token. Without --title or --remove the body is read from the
/// input, in the Mac's JSON. Without --token the token comes from CUMBA_SCRIPT_TOKEN.
/// </summary>
/// <param name="Body">The request body; null when it comes from the input.</param>
public sealed record ScriptCommand(JsonObject? Body, string? Token)
{
    /// <summary>Null when an argument is unknown, misses its value or isn't a number where one is needed.</summary>
    public static ScriptCommand? Parse(IReadOnlyList<string> args)
    {
        var body = new JsonObject();
        string? token = null;
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            if (name == "--remove")
            {
                body["remove"] = true;
                continue;
            }
            if (i + 1 >= args.Count)
            {
                return null;
            }
            var value = args[++i];
            switch (name)
            {
                case "--id" or "--title" or "--symbol":
                    body[name[2..]] = value;
                    break;
                case "--progress" or "--duration":
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
                    {
                        return null;
                    }
                    body[name[2..]] = number;
                    break;
                case "--token":
                    token = value;
                    break;
                default:
                    return null;
            }
        }
        var fromInput = body["title"] is null && body["remove"] is null;
        return new ScriptCommand(fromInput ? null : body, token);
    }

    /// <summary>The Mac's "Copy Example Command", for PowerShell, with this Cumba.exe and the token.</summary>
    public static string Example(string exePath, string token) =>
        $"& \"{exePath}\" --activity --token {token} --id build --title \"Build done\" --symbol hammer --duration 5";
}
