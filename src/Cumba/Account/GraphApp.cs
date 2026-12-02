namespace Cumba.Account;

/// <summary>
/// Cumba's registration in Microsoft Entra, in one place. The developer registers the app once
/// (the guide is in the shared notes) and writes its Application (client) ID here; people who
/// use Cumba only sign in. While it's the placeholder, the Microsoft account can't be
/// connected and Settings says so; the calendar's ICS addresses work either way.
/// </summary>
internal static class GraphApp
{
    // PLACEHOLDER: replace with the Application (client) ID from the Entra registration.
    public const string ClientId = "00000000-0000-0000-0000-000000000000";

    /// <summary>Work, school and personal Microsoft accounts.</summary>
    public const string Authority = "https://login.microsoftonline.com/common";

    /// <summary>The only hosts the account talks to.</summary>
    public static readonly IReadOnlyList<string> Hosts = ["login.microsoftonline.com", Core.Graph.GraphUrls.Host];

    public static bool IsConfigured => Guid.TryParse(ClientId, out var id) && id != Guid.Empty;

    /// <summary>Each widget asks for its own permission the first time it's connected, never more.</summary>
    public static class Scopes
    {
        public const string Calendar = "Calendars.Read";
        public const string Tasks = "Tasks.ReadWrite";
        public const string NotesRead = "Notes.Read";
        public const string NotesCreate = "Notes.Create";
        /// <summary>The account's name for Settings.</summary>
        public const string Profile = "User.Read";
    }
}
