using Cumba.Shell;

namespace Cumba.Account;

internal enum AccountState
{
    /// <summary>This build has no client ID (GraphApp holds the placeholder).</summary>
    NotConfigured,
    SignedOut,
    SignedIn,
}

/// <summary>A signed-in account: the name Settings shows and the permissions granted so far.</summary>
internal sealed record AccountSession(string Name, IReadOnlySet<string> Scopes);

/// <summary>How the sign-in itself is done: the library and the window it shows.</summary>
internal interface IAccountBackend
{
    /// <summary>The account saved last time, without a window; null when there's none.</summary>
    Task<AccountSession?> RestoreAsync();

    /// <summary>Signs in from Settings, asking for these permissions; null when cancelled.</summary>
    Task<AccountSession?> SignInAsync(IReadOnlyCollection<string> scopes, IntPtr owner, CancellationToken cancel);

    /// <summary>An access token without a window; null when the account has to sign in again.</summary>
    Task<string?> TokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancel);

    /// <summary>Forgets the account and everything kept for it.</summary>
    Task SignOutAsync();
}

/// <summary>
/// The Microsoft account behind the Calendar, To-dos and Notes widgets, on the UI thread.
/// Connecting starts only from Settings (a window the sign-in can't hide behind); each
/// widget adds its own permission the first time; disconnecting forgets everything Cumba
/// kept. What the widgets read stays in memory.
/// </summary>
internal sealed class MicrosoftAccount
{
    private readonly IAccountBackend? backend;
    private AccountSession? session;

    public MicrosoftAccount(IAccountBackend? backend)
    {
        this.backend = GraphApp.IsConfigured ? backend : null;
        Shared = this;
    }

    public static MicrosoftAccount? Shared { get; private set; }

    /// <summary>The state or the account changed; on the UI thread.</summary>
    public event Action? Changed;

    public AccountState State => backend is null ? AccountState.NotConfigured : session is null ? AccountState.SignedOut : AccountState.SignedIn;

    public string? Name => session?.Name;

    /// <summary>The last sign-in was refused or failed (shown in Settings until the next try).</summary>
    public bool LastTryFailed { get; private set; }

    public bool Has(string scope) => session?.Scopes.Contains(scope) == true;

    /// <summary>At start: the account saved last time, without a window.</summary>
    public async Task RestoreAsync()
    {
        if (backend is null)
        {
            return;
        }
        try
        {
            session = await backend.RestoreAsync();
            Log.Write($"microsoft account restored={session is not null}");
        }
        catch (Exception e)
        {
            Log.Write($"microsoft account not restored: {e.GetType().Name}");
        }
        Changed?.Invoke();
    }

    /// <summary>From Settings: signs in, or adds permissions to the account that's signed in.</summary>
    public async Task<bool> ConnectAsync(IntPtr owner, params string[] scopes)
    {
        if (backend is null)
        {
            return false;
        }
        var wanted = new HashSet<string>(session?.Scopes ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase) { GraphApp.Scopes.Profile };
        wanted.UnionWith(scopes);
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var signedIn = await backend.SignInAsync(wanted, owner, cancel.Token);
            LastTryFailed = signedIn is null;
            if (signedIn is not null)
            {
                session = signedIn;
            }
            Log.Write($"microsoft account connect ok={signedIn is not null}");
        }
        catch (Exception e)
        {
            LastTryFailed = true;
            Log.Write($"microsoft account connect failed: {e.GetType().Name}");
        }
        Changed?.Invoke();
        return session is not null && scopes.All(Has);
    }

    public async Task DisconnectAsync()
    {
        session = null;
        LastTryFailed = false;
        if (backend is not null)
        {
            try
            {
                await backend.SignOutAsync();
            }
            catch (Exception e)
            {
                Log.Write($"microsoft account sign out failed: {e.GetType().Name}");
            }
        }
        Log.Write($"microsoft account disconnected");
        Changed?.Invoke();
    }

    /// <summary>A token for a widget's request; null when the account isn't there or must sign in again.</summary>
    public async Task<string?> TokenAsync(IReadOnlyCollection<string> scopes, CancellationToken cancel = default)
    {
        if (backend is null || session is null || !scopes.All(Has))
        {
            return null;
        }
        try
        {
            return await backend.TokenAsync(scopes, cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Write($"microsoft token failed: {e.GetType().Name}");
            return null;
        }
    }
}
