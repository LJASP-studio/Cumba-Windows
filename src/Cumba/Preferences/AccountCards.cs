using Cumba.Account;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Microsoft account card of the Calendar, To-dos and Notes settings and of Permissions:
/// connect (asking for the permissions that page needs), connected as whom with Disconnect,
/// or that this copy has no Entra registration yet.
/// </summary>
internal static class AccountCards
{
    /// <param name="scopes">What this page's widget needs; Permissions passes none.</param>
    /// <param name="connected">After a sign-in that granted them.</param>
    /// <param name="rebuild">Builds the page again, focusing this automation id.</param>
    public static Border Build(AppModel model, string[] scopes, Action? connected, Action<string> rebuild)
    {
        string L(string key) => model.Strings[key];
        var account = MicrosoftAccount.Shared;
        if (account is null || account.State == AccountState.NotConfigured)
        {
            return SettingsUi.Card(L("win-permission-microsoft"), null, L("win-ms-not-configured"));
        }
        if (account.State == AccountState.SignedIn && scopes.All(account.Has))
        {
            var disconnect = new Button { Content = L("win-ms-disconnect") };
            AutomationProperties.SetAutomationId(disconnect, "account-disconnect");
            disconnect.Click += async (_, _) =>
            {
                disconnect.IsEnabled = false;
                await account.DisconnectAsync();
                rebuild("account-connect");
            };
            return SettingsUi.Card(model.Strings.Format("win-ms-connected", account.Name ?? ""), disconnect, L("win-permission-microsoft-help"));
        }
        var connect = new Button { Content = L("win-ms-connect") };
        AutomationProperties.SetAutomationId(connect, "account-connect");
        var card = SettingsUi.Card(L("win-permission-microsoft"), connect, L("win-permission-microsoft-help"));
        connect.Click += async (_, _) =>
        {
            connect.IsEnabled = false;
            connect.Content = L("win-ms-browser");
            // Settings is the window in front: the sign-in opens over it, never behind the panel.
            var ok = await account.ConnectAsync(Native.GetForegroundWindow(), scopes);
            if (ok)
            {
                connected?.Invoke();
            }
            rebuild(ok ? "account-disconnect" : "account-connect");
        };
        return card;
    }

    /// <summary>The note under an account card: what goes to Microsoft and what stays here.</summary>
    public static TextBlock Privacy(AppModel model)
    {
        var note = SettingsUi.Secondary(model.Strings["win-ms-privacy"]);
        note.Margin = new Thickness(1, 4, 0, 0);
        return note;
    }
}
