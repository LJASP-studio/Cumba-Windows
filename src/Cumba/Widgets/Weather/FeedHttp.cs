using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Cumba.Widgets;

/// <summary>An answer other than 200 OK; only its status is kept, never the address.</summary>
internal sealed class FeedHttpException(HttpStatusCode status) : Exception($"HTTP {(int)status}")
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// The one HTTP client of the internet widgets (Weather, Calendar, Lyrics): no cookies, no
/// cache, a short timeout and a plain User-Agent naming the app (LRCLIB asks clients to say
/// who they are). Answers are read up to a size limit. Errors are described without the
/// address, because a calendar address is a secret.
/// </summary>
internal static class FeedHttp
{
    private static readonly Lazy<HttpClient> Shared = new(Create);

    public static HttpClient Client => Shared.Value;

    private static HttpClient Create()
    {
        var handler = new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        var version = typeof(FeedHttp).Assembly.GetName().Version;
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Cumba", $"{version?.Major ?? 0}.{version?.Minor ?? 0}.{version?.Build ?? 0}"));
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://cumbanotch.com)"));
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        return client;
    }

    /// <summary>
    /// The body of a GET as text (UTF-8 unless the server says otherwise); FeedHttpException
    /// for another status, InvalidDataException past <paramref name="maxBytes"/>.
    /// </summary>
    public static async Task<string> GetStringAsync(Uri uri, int maxBytes, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new FeedHttpException(response.StatusCode);
        }
        if (response.Content.Headers.ContentLength is { } length && length > maxBytes)
        {
            throw new InvalidDataException("The answer is too large.");
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidDataException("The answer is too large.");
            }
            buffer.Write(chunk, 0, read);
        }
        var encoding = Encoding.UTF8;
        if (response.Content.Headers.ContentType?.CharSet is { Length: > 0 } charset)
        {
            try
            {
                encoding = Encoding.GetEncoding(charset.Trim('"'));
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException)
            {
                // Unknown names fall back to UTF-8, which every feed here uses anyway.
            }
        }
        return encoding.GetString(buffer.GetBuffer(), 0, (int)buffer.Length).TrimStart('﻿');
    }

    /// <summary>What went wrong, for the log: the kind of error and a status, never an address.</summary>
    public static string Describe(Exception e) => e switch
    {
        FeedHttpException http => $"status {(int)http.Status}",
        HttpRequestException { StatusCode: { } status } => $"status {(int)status}",
        HttpRequestException request => $"connection ({request.HttpRequestError})",
        TaskCanceledException => "timed out",
        _ => e.GetType().Name,
    };
}
