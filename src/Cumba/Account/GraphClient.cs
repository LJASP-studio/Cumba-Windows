using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cumba.Core.Graph;

namespace Cumba.Account;

/// <summary>
/// Requests to Microsoft Graph for the widgets: always to graph.microsoft.com over https,
/// with the account's token, no cookies, no redirects followed (a token never goes
/// elsewhere) and answers read up to 8 MB. Errors carry Graph's code and status only.
/// </summary>
internal static class GraphClient
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private static readonly Lazy<HttpClient> Shared = new(() => new HttpClient(new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(10),
    })
    { Timeout = TimeSpan.FromSeconds(30) });

    public static Task<JsonElement> GetAsync(string pathOrUrl, IReadOnlyCollection<string> scopes, CancellationToken cancel = default) =>
        SendAsync(HttpMethod.Get, pathOrUrl, null, null, scopes, cancel);

    public static Task<JsonElement> SendJsonAsync(HttpMethod method, string path, string json, IReadOnlyCollection<string> scopes, CancellationToken cancel = default) =>
        SendAsync(method, path, json, "application/json", scopes, cancel);

    public static Task<JsonElement> SendHtmlAsync(string path, string html, IReadOnlyCollection<string> scopes, CancellationToken cancel = default) =>
        SendAsync(HttpMethod.Post, path, html, "text/html", scopes, cancel);

    private static async Task<JsonElement> SendAsync(
        HttpMethod method, string pathOrUrl, string? body, string? contentType, IReadOnlyCollection<string> scopes, CancellationToken cancel)
    {
        var uri = pathOrUrl.StartsWith('/') ? GraphUrls.For(pathOrUrl) : new Uri(pathOrUrl);
        if (uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals(GraphUrls.Host, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Graph requests go to Graph only.", nameof(pathOrUrl));
        }
        var token = MicrosoftAccount.Shared is { } account ? await account.TokenAsync(scopes, cancel) : null;
        if (token is null)
        {
            throw new GraphException(401, "signInRequired");
        }
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, contentType ?? "application/json");
        }
        using var response = await Shared.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        var text = await ReadAsync(response, cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter?.Delta;
            throw GraphJson.Error((int)response.StatusCode, text, retry);
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static async Task<string> ReadAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        if (response.Content.Headers.ContentLength is { } length && length > MaxBytes)
        {
            throw new InvalidDataException("The answer is too large.");
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                throw new InvalidDataException("The answer is too large.");
            }
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
