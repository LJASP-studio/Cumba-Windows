using Cumba.Core.Ics;
using Cumba.Shell;
using Windows.Security.Credentials;

namespace Cumba.Widgets;

/// <summary>
/// The calendars' secret addresses, kept in Windows' Credential Locker (Credential Manager >
/// Web Credentials, resource "Cumba Calendar", one entry per address under its id), never in
/// settings.json or the log. Every call runs off the UI thread.
/// </summary>
internal static class CalendarSecret
{
    public const string Resource = "Cumba Calendar";

    /// <summary>The address saved under this id; null when there's none or the locker can't be read.</summary>
    public static Task<Uri?> ReadAsync(string id) => Task.Run(() =>
    {
        try
        {
            var credential = new PasswordVault().Retrieve(Resource, id);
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

    /// <summary>Keeps an address under its id; throws when the locker refuses it.</summary>
    public static Task SaveAsync(string id, Uri address) => Task.Run(() =>
    {
        var vault = new PasswordVault();
        Remove(vault, id);
        vault.Add(new PasswordCredential(Resource, id, address.AbsoluteUri));
    });

    public static Task RemoveAsync(string id) => Task.Run(() => Remove(new PasswordVault(), id));

    private static void Remove(PasswordVault vault, string id)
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
        foreach (var credential in saved.Where(c => c.UserName == id))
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
