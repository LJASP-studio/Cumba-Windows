using Cumba.Core.Ics;
using Cumba.Shell;
using Windows.Security.Credentials;

namespace Cumba.Widgets;

/// <summary>
/// The calendar's secret address, kept in Windows' Credential Locker (Credential Manager >
/// Web Credentials, resource "Cumba Calendar"), never in settings.json or the log. Every
/// call runs off the UI thread.
/// </summary>
internal static class CalendarSecret
{
    public const string Resource = "Cumba Calendar";
    private const string UserName = "ics";

    /// <summary>The saved address; null when there's none or the locker can't be read.</summary>
    public static Task<Uri?> ReadAsync() => Task.Run(() =>
    {
        try
        {
            var credential = new PasswordVault().Retrieve(Resource, UserName);
            credential.RetrievePassword();
            return IcsAddress.Normalize(credential.Password);
        }
        catch (Exception e)
        {
            // Retrieve throws when nothing is saved under the resource.
            Log.Write($"calendar address not read: {e.GetType().Name}");
            return null;
        }
    });

    /// <summary>Keeps the address in place of any earlier one; throws when the locker refuses it.</summary>
    public static Task SaveAsync(Uri address) => Task.Run(() =>
    {
        var vault = new PasswordVault();
        RemoveAll(vault);
        vault.Add(new PasswordCredential(Resource, UserName, address.AbsoluteUri));
    });

    public static Task RemoveAsync() => Task.Run(() => RemoveAll(new PasswordVault()));

    private static void RemoveAll(PasswordVault vault)
    {
        IReadOnlyList<PasswordCredential> saved;
        try
        {
            saved = vault.FindAllByResource(Resource);
        }
        catch (Exception)
        {
            // FindAllByResource throws when there are none.
            return;
        }
        foreach (var credential in saved)
        {
            try
            {
                vault.Remove(credential);
            }
            catch (Exception e)
            {
                Log.Write($"calendar address not removed: {e.GetType().Name}");
            }
        }
    }
}
