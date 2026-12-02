using Cumba.Core.Live;
using Cumba.Core.Scripts;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Windows.Security.Credentials;

namespace Cumba.Scripts;

/// <summary>
/// The Mac's Script API on Windows: <c>Cumba.exe --activity</c> reaches Cumba over the
/// agents' private pipe with the scripts' own token, and the activity shows beside the notch
/// for its time. Off by default (Settings > Connections). The token lives in Windows'
/// Credential Locker (resource "Cumba Scripts"), never in settings.json or the log.
/// </summary>
internal sealed class ScriptService
{
    /// <summary>The Mac's settings key.</summary>
    public const string EnabledKey = "scriptActivitiesEnabled";
    private const string Resource = "Cumba Scripts";
    private const string UserName = "token";

    private readonly AppModel model;
    private readonly LiveActivities live;
    private string? token;
    private bool enabled;

    public ScriptService(AppModel model, LiveActivities live)
    {
        this.model = model;
        this.live = live;
        Shared = this;
        model.Changed += what =>
        {
            if ((what & ModelChange.Widgets) != 0)
            {
                _ = ApplySettingAsync();
            }
        };
    }

    /// <summary>The one service, for Settings > Connections (whose context has no services).</summary>
    public static ScriptService? Shared { get; private set; }

    /// <summary>Scripts were turned on or off; the pipe follows.</summary>
    public event Action<bool>? EnabledChanged;

    public Task StartAsync() => ApplySettingAsync();

    /// <summary>The token, made the first time it's needed.</summary>
    public async Task<string?> TokenAsync()
    {
        token ??= await Task.Run(LoadOrCreate);
        return token;
    }

    /// <summary>A request from <c>Cumba.exe --activity</c>, on the UI thread; the answer is its exit code.</summary>
    public int Receive(string? givenToken, byte[] body)
    {
        var (answer, activity) = ScriptActivity.Answer(enabled, token, givenToken, body);
        if (activity is not null)
        {
            Show(activity);
        }
        return (int)answer;
    }

    private void Show(ScriptActivity activity)
    {
        var id = "script." + activity.Id;
        if (activity.Remove)
        {
            live.Dismiss(id);
            return;
        }
        // The same id on screen is updated in place, so a script's progress doesn't rebuild the view.
        var peek = live.Current is ScriptPeek current && current.Id == id ? current : new ScriptPeek(id);
        peek.Set(activity);
        live.Show(id, LivePriority.Script, peek, activity.Duration);
    }

    private async Task ApplySettingAsync()
    {
        var on = model.Settings.GetFlag(EnabledKey, false);
        if (on == enabled)
        {
            return;
        }
        enabled = on;
        if (on)
        {
            await TokenAsync();
        }
        // Activities already beside the notch stay until their time is up, as on the Mac.
        Log.Write($"scripts {(on ? "on" : "off")}");
        EnabledChanged?.Invoke(on);
    }

    private static string? LoadOrCreate()
    {
        var vault = new PasswordVault();
        try
        {
            var saved = vault.Retrieve(Resource, UserName);
            saved.RetrievePassword();
            if (saved.Password.Length == 64)
            {
                return saved.Password;
            }
        }
        catch (Exception)
        {
            // Retrieve throws when nothing is saved yet.
        }
        try
        {
            var made = ScriptToken.New();
            vault.Add(new PasswordCredential(Resource, UserName, made));
            return made;
        }
        catch (Exception e)
        {
            Log.Write($"script token not saved: {e.GetType().Name}");
            return null;
        }
    }
}
