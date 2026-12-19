using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;

namespace Folio.Core.Net;

/// <summary>How a <see cref="RemoteResourceProxy"/> request ended.</summary>
public enum RemoteFetchOutcome
{
    /// <summary>The server answered (any status); its answer is passed on.</summary>
    Fetched,

    /// <summary>Refused before or at connect: a local or private address, a refused name, a name that did not resolve, a method
    /// or URL the options do not allow. Answered 403.</summary>
    Refused,

    /// <summary>A network, TLS or protocol failure. Answered 502.</summary>
    Failed,

    /// <summary>The answer (or the request body) is larger than the cap. Answered 502 (413 for a request body).</summary>
    TooLarge,

    /// <summary>No complete answer within the timeout. Answered 504.</summary>
    TimedOut,
}

/// <summary>A request a web view made, to be fetched by the host.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Url">The absolute URL the page asked for.</param>
/// <param name="Headers">The page's request headers; hop-by-hop, cookie, credential and conditional headers are dropped.</param>
/// <param name="Body">The request body, if any.</param>
public sealed record RemoteFetchRequest(string Method, string Url, IReadOnlyList<KeyValuePair<string, string>> Headers, byte[]? Body = null);

/// <summary>What to answer the web view with (also for a refusal or failure, so the caller always has a response).</summary>
public sealed record RemoteFetchResponse(
    RemoteFetchOutcome Outcome,
    int StatusCode,
    string ReasonPhrase,
    IReadOnlyList<KeyValuePair<string, string>> Headers,
    byte[]? Body,
    string? Problem)
{
    /// <summary>The headers as one <c>Name: value</c> block separated by CRLF (WebView2's response header format).</summary>
    public string HeadersText => string.Join("\r\n", Headers.Select(h => h.Key + ": " + h.Value));

    /// <summary>The value of the first header named <paramref name="name"/>, or null.</summary>
    public string? Header(string name) => Headers.FirstOrDefault(h => h.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
}

/// <summary>What one <see cref="RemoteResourceProxy"/> allows (ADR 0407).</summary>
public sealed record RemoteProxyOptions
{
    /// <summary>Markdown preview images (ADR 0234): GET only, redirects followed by the host (each hop checked), 20 MiB, 20 s.</summary>
    public static RemoteProxyOptions Images { get; } = new()
    {
        AllowedMethods = Methods("GET"),
        MaxRedirects = 3,
        MaxResponseBytes = 20L * 1024 * 1024,
        Timeout = TimeSpan.FromSeconds(20),
    };

    /// <summary>
    /// HTML view requests (ADR 0404): the usual methods, redirects passed back to the view (which asks again through its
    /// filter), 64 MiB, 30 s, and a CSP that limits every proxied document and worker to http(s) connections, so a remote frame
    /// or worker cannot open a WebSocket (which never reaches the request filter).
    /// </summary>
    public static RemoteProxyOptions Pages { get; } = new()
    {
        AllowedMethods = Methods("GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"),
        MaxRedirects = 0,
        MaxResponseBytes = 64L * 1024 * 1024,
        Timeout = TimeSpan.FromSeconds(30),
        ContentSecurityPolicy = "connect-src https: http: data: blob:",
    };

    /// <summary>Upper-case methods that are fetched; anything else is refused.</summary>
    public IReadOnlySet<string> AllowedMethods { get; init; } = Methods("GET");

    /// <summary>0: a redirect is answered to the view as it came. Above 0: followed by the host, at most this many times.</summary>
    public int MaxRedirects { get; init; }

    /// <summary>The largest response body passed on; a larger one fails as <see cref="RemoteFetchOutcome.TooLarge"/>.</summary>
    public long MaxResponseBytes { get; init; } = 20L * 1024 * 1024;

    /// <summary>The largest request body sent.</summary>
    public long MaxRequestBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>Time for the whole request, waiting for a free slot included.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Requests in flight at once; the rest wait (memory is bounded by this times <see cref="MaxResponseBytes"/>).</summary>
    public int MaxConcurrentRequests { get; init; } = 6;

    /// <summary>A set of upper-case method names.</summary>
    public static IReadOnlySet<string> Methods(params string[] names) => new HashSet<string>(names, StringComparer.Ordinal);

    /// <summary>When set, added as an extra <c>Content-Security-Policy</c> header to every answer.</summary>
    public string? ContentSecurityPolicy { get; init; }
}

/// <summary>
/// Fetches a web view's remote request in the host (ADR 0407) so the connection goes to an address the host checked
/// (<see cref="RemoteAddressGuard"/>), never to one Chromium resolved by itself. The answer is buffered whole up to a cap: WebView2
/// documents that <c>CoreWebView2WebResourceResponse.Content</c> "must have all the content data available by the time the
/// WebResourceRequested event deferral of this response is completed", so a stream still being filled from the network may not
/// be handed over (ADR 0407 addendum, folio-qs3). It is passed back with the server's status and headers,
/// less cookies, hop-by-hop and encoding headers. Never throws for a network, HTTP or size problem: every outcome is an answer.
/// </summary>
public sealed class RemoteResourceProxy : IDisposable
{
    private static readonly HashSet<string> DroppedRequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Connection", "Keep-Alive", "Proxy-Authorization", "Proxy-Connection", "TE", "Trailer", "Transfer-Encoding", "Upgrade",
        "Cookie", "Cookie2", "Authorization", "Content-Length", "Accept-Encoding", "Expect", "Referer",
        "If-None-Match", "If-Modified-Since", "If-Match", "If-Unmodified-Since",
    };

    private static readonly HashSet<string> DroppedResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Set-Cookie", "Set-Cookie2", "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Connection", "Transfer-Encoding", "Trailer",
        "Upgrade", "Content-Length", "Content-Encoding", "Alt-Svc", "WWW-Authenticate",
    };

    private readonly RemoteProxyOptions _options;
    private readonly RemoteAddressGuard _guard;
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _slots;
    private readonly TimeProvider _time;

    /// <param name="guard">Default: a guard with the public-address rule. Tests pass one that lets a loopback server through.</param>
    /// <param name="time">Default: the system clock. Tests pass one whose timers never fire, to check the clock-based limit.</param>
    public RemoteResourceProxy(RemoteProxyOptions options, RemoteAddressGuard? guard = null, TimeProvider? time = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxConcurrentRequests, 1);
        _guard = guard ?? new RemoteAddressGuard();
        _time = time ?? TimeProvider.System;
        _client = new HttpClient(_guard.CreateHandler(options.MaxRedirects), disposeHandler: true) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _slots = new SemaphoreSlim(options.MaxConcurrentRequests);
    }

    /// <summary>The options this proxy applies.</summary>
    public RemoteProxyOptions Options => _options;

    /// <summary>Fetches <paramref name="request"/>; see the class remarks. Throws only when <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task<RemoteFetchResponse> FetchAsync(RemoteFetchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        string method = request.Method.ToUpperInvariant();
        if (!_options.AllowedMethods.Contains(method))
        {
            return Fail(RemoteFetchOutcome.Refused, $"method {method} is not loaded remotely");
        }

        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? uri))
        {
            return Fail(RemoteFetchOutcome.Refused, "not a valid URL");
        }

        if (_guard.CheckUrl(uri) is { } urlProblem)
        {
            return Fail(RemoteFetchOutcome.Refused, urlProblem);
        }

        if (request.Body is { } requestBody && requestBody.LongLength > _options.MaxRequestBytes)
        {
            return Fail(RemoteFetchOutcome.TooLarge, "the request body is too large", 413, "Content Too Large");
        }

        long started = _time.GetTimestamp();
        using var deadline = new CancellationTokenSource(_options.Timeout, _time);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        bool slot = false;
        try
        {
            await _slots.WaitAsync(timeout.Token).ConfigureAwait(false);
            slot = true;
            using HttpRequestMessage message = Build(method, uri, request);
            using HttpResponseMessage response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength > _options.MaxResponseBytes)
            {
                return Fail(RemoteFetchOutcome.TooLarge, "the answer is larger than " + Mib(_options.MaxResponseBytes));
            }

            byte[]? body = null;
            int status = (int)response.StatusCode;
            if (method != "HEAD" && status != 204 && status != 304)
            {
                await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                body = await ReadCappedAsync(stream, _options.MaxResponseBytes, timeout.Token).ConfigureAwait(false);
                if (body is null)
                {
                    return Fail(RemoteFetchOutcome.TooLarge, "the answer is larger than " + Mib(_options.MaxResponseBytes));
                }
            }

            // The cancel timer needs a free pool thread; on a starved pool it can run after the answer is already complete, and a
            // finished read then wins the race. The time limit is a property of the answer, not of the timer: judge it by the clock.
            if (_time.GetElapsedTime(started) >= _options.Timeout)
            {
                return Fail(RemoteFetchOutcome.TimedOut, $"no answer within {_options.Timeout.TotalSeconds:0} s");
            }

            return new RemoteFetchResponse(RemoteFetchOutcome.Fetched, status, ReasonOf(response), ResponseHeaders(response), body, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(RemoteFetchOutcome.TimedOut, WithNote($"no answer within {_options.Timeout.TotalSeconds:0} s", uri));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or SocketException or AuthenticationException or InvalidOperationException)
        {
            return Find<RemoteAddressRefusedException>(e) is { } refused
                ? Fail(RemoteFetchOutcome.Refused, refused.Message)
                : Fail(RemoteFetchOutcome.Failed, WithNote("the request failed (" + (Find<RemoteProxyTunnelException>(e) ?? Innermost(e)).Message + ")", uri));
        }
        finally
        {
            if (slot)
            {
                _slots.Release();
            }
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _slots.Dispose();
    }

    private static HttpRequestMessage Build(string method, Uri uri, RemoteFetchRequest request)
    {
        var message = new HttpRequestMessage(new HttpMethod(method), uri);
        if (request.Body is { Length: > 0 } body)
        {
            message.Content = new ByteArrayContent(body);
        }

        foreach ((string name, string value) in request.Headers)
        {
            if (DroppedRequestHeaders.Contains(name) || name.StartsWith("Proxy-", StringComparison.OrdinalIgnoreCase) || HasLineBreak(name) || HasLineBreak(value))
            {
                continue;
            }

            if (!message.Headers.TryAddWithoutValidation(name, value))
            {
                message.Content?.Headers.TryAddWithoutValidation(name, value);
            }
        }

        if (message.Headers.UserAgent.Count == 0)
        {
            message.Headers.UserAgent.Add(new ProductInfoHeaderValue("Folio", "1.0"));
        }

        return message;
    }

    private List<KeyValuePair<string, string>> ResponseHeaders(HttpResponseMessage response)
    {
        var headers = new List<KeyValuePair<string, string>>();
        foreach ((string name, IEnumerable<string> values) in response.Headers.Concat(response.Content.Headers))
        {
            if (DroppedResponseHeaders.Contains(name) || name.StartsWith("Proxy-", StringComparison.OrdinalIgnoreCase) || HasLineBreak(name))
            {
                continue;
            }

            foreach (string value in values)
            {
                headers.Add(new(name, Clean(value)));
            }
        }

        if (_options.ContentSecurityPolicy is { } csp)
        {
            headers.Add(new("Content-Security-Policy", csp));
        }

        return headers;
    }

    private RemoteFetchResponse Fail(RemoteFetchOutcome outcome, string? problem, int? status = null, string? reason = null)
    {
        (int code, string phrase) = status is { } given
            ? (given, reason ?? "Error")
            : outcome switch
            {
                RemoteFetchOutcome.Refused => (403, "Forbidden"),
                RemoteFetchOutcome.TimedOut => (504, "Gateway Timeout"),
                _ => (502, "Bad Gateway"),
            };
        var headers = new List<KeyValuePair<string, string>> { new("Content-Type", "text/plain"), new("Cache-Control", "no-store") };
        if (_options.ContentSecurityPolicy is { } csp)
        {
            headers.Add(new("Content-Security-Policy", csp));
        }

        return new RemoteFetchResponse(outcome, code, phrase, headers, null, problem);
    }

    /// <summary><paramref name="problem"/>, plus the automatic-proxy note when it may explain a failed direct connection.</summary>
    private string WithNote(string problem, Uri uri) => _guard.DirectConnectionNote(uri) is { } note ? problem + ". " + note : problem;

    private static async Task<byte[]?> ReadCappedAsync(Stream stream, long cap, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > cap)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string ReasonOf(HttpResponseMessage response) =>
        string.IsNullOrWhiteSpace(response.ReasonPhrase) || HasLineBreak(response.ReasonPhrase)
            ? (response.IsSuccessStatusCode ? "OK" : "Status " + (int)response.StatusCode)
            : response.ReasonPhrase;

    private static string Mib(long bytes) => $"{bytes / (1024 * 1024)} MiB";

    private static bool HasLineBreak(string text) => text.AsSpan().IndexOfAny('\r', '\n') >= 0;

    private static string Clean(string value) => HasLineBreak(value) ? value.Replace('\r', ' ').Replace('\n', ' ') : value;

    private static T? Find<T>(Exception? e)
        where T : Exception
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is T match)
            {
                return match;
            }
        }

        return null;
    }

    private static Exception Innermost(Exception e)
    {
        while (e.InnerException is { } inner)
        {
            e = inner;
        }

        return e;
    }
}
