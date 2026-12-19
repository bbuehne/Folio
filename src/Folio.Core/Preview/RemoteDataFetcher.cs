using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Folio.Core.Net;

namespace Folio.Core.Preview;

/// <summary>
/// Fetches remote chart or map data (folio-7aq.20, ADR 0310) for a document whose remote content is allowed (ADR 0234).
/// Unlike a remote image, the response is readable by the page, so the fetch is narrower:
/// <list type="bullet">
/// <item>GET over http or https only, to a DNS name or IP literal, with no user name, never a Folio host;</item>
/// <item>only to public addresses, by the shared rule of ADR 0407 (<see cref="RemoteAddressGuard"/>): every connection
/// (redirects included) resolves the name in the host, keeps the allowed addresses and connects to exactly those, so a
/// document cannot read a local service, also not through DNS rebinding;</item>
/// <item>no proxy (a proxy would connect for us and bypass that check), no cookies, no credentials, at most 3 redirects
/// (never https to http);</item>
/// <item>at most <see cref="DocumentDataFiles.MaxFileBytes"/> and <see cref="DefaultTimeout"/>.</item>
/// </list>
/// </summary>
public sealed class RemoteDataFetcher : IDisposable
{
    /// <summary>Time for the whole request: a chart block gives up after 10 s anyway.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private readonly HttpClient _client;
    private readonly RemoteAddressGuard _guard;

    /// <param name="isAllowedAddress">Which addresses may be connected to; default: public and not this machine's
    /// (<see cref="RemoteAddressGuard"/>). Tests only.</param>
    /// <param name="timeout">Default <see cref="DefaultTimeout"/>.</param>
    public RemoteDataFetcher(Func<IPAddress, bool>? isAllowedAddress = null, TimeSpan? timeout = null)
        : this(new RemoteAddressGuard(isAllowedAddress), timeout)
    {
    }

    /// <param name="guard">Resolves and checks every connection (ADR 0407).</param>
    /// <param name="timeout">Default <see cref="DefaultTimeout"/>.</param>
    public RemoteDataFetcher(RemoteAddressGuard guard, TimeSpan? timeout = null)
    {
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _client = new HttpClient(_guard.CreateHandler(maxRedirects: 3), disposeHandler: true) { Timeout = timeout ?? DefaultTimeout };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Folio", "1.0"));
    }

    /// <summary>
    /// Checks <paramref name="url"/> without any network access: an absolute http or https URL with a host, no user
    /// name, and a host name <see cref="RemoteAddressPolicy.CheckHostName"/> accepts (not a Folio host, <c>localhost</c>,
    /// <c>.local</c> or single-label name). IP literals are judged by the fetcher's address rule. Returns null when
    /// acceptable, else the reason.
    /// </summary>
    public static string? CheckUrl(string url, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrEmpty(url) || url.Length > 4096 || !Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed))
        {
            return "not a valid URL";
        }

        if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
        {
            return "only http and https data can be loaded";
        }

        if (parsed.UserInfo.Length != 0 || parsed.Host.Length == 0 || parsed.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return "not a plain http or https URL";
        }

        string host = RemoteAddressPolicy.HostOf(parsed);
        if (!RemoteAddressPolicy.TryParseLiteral(host, out _) && RemoteAddressPolicy.CheckHostName(host) is { } problem)
        {
            return problem;
        }

        uri = parsed;
        return null;
    }

    /// <summary>True for a public unicast address; the shared rule <see cref="RemoteAddressPolicy.IsPublicAddress"/> (ADR 0407).</summary>
    public static bool IsPublicAddress(IPAddress address) => RemoteAddressPolicy.IsPublicAddress(address);

    /// <summary>Fetches <paramref name="url"/> as text; never throws for a network, HTTP or size problem.</summary>
    public async Task<DataReadResult> FetchTextAsync(string url, CancellationToken cancellationToken = default)
    {
        if ((CheckUrl(url, out Uri? uri) ?? _guard.CheckUrl(uri)) is { } problem)
        {
            return DataReadResult.Fail(DocumentFileProblem.Refused, problem);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return DataReadResult.Fail(
                    response.StatusCode == HttpStatusCode.NotFound ? DocumentFileProblem.NotFound : DocumentFileProblem.Refused,
                    $"the server answered {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            if (response.Content.Headers.ContentLength > DocumentDataFiles.MaxFileBytes)
            {
                return DataReadResult.Fail(DocumentFileProblem.TooLarge, DocumentDataFiles.TooLargeReason);
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            byte[]? bytes = await DocumentDataFiles.ReadCappedAsync(body, DocumentDataFiles.MaxFileBytes, cancellationToken).ConfigureAwait(false);
            return bytes is null
                ? DataReadResult.Fail(DocumentFileProblem.TooLarge, DocumentDataFiles.TooLargeReason)
                : new DataReadResult(DocumentDataFiles.Decode(bytes, CharsetOf(response)), DocumentFileProblem.None, null);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or SocketException)
        {
            string reason = e is HttpRequestException { InnerException: RemoteProxyTunnelException tunnel } ? tunnel.Message : e.Message;
            return DataReadResult.Fail(DocumentFileProblem.Refused, WithNote($"the data could not be fetched ({reason})", uri!));
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DataReadResult.Fail(DocumentFileProblem.Refused, WithNote($"the server did not answer within {_client.Timeout.TotalSeconds:0} s", uri!));
        }
    }

    private string WithNote(string problem, Uri uri) => _guard.DirectConnectionNote(uri) is { } note ? problem + ". " + note : problem;

    public void Dispose() => _client.Dispose();

    private static Encoding? CharsetOf(HttpResponseMessage response)
    {
        string? charset = response.Content.Headers.ContentType?.CharSet?.Trim('"', ' ');
        if (string.IsNullOrEmpty(charset))
        {
            return null;
        }

        try
        {
            return Encoding.GetEncoding(charset);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
