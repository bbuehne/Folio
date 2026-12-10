using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace Folio.Core.Preview;

/// <summary>
/// Fetches remote chart or map data (folio-7aq.20, ADR 0310) for a document whose remote content is allowed (ADR 0234).
/// Unlike a remote image, the response is readable by the page, so the fetch is narrower:
/// <list type="bullet">
/// <item>GET over http or https only, to a DNS name or IP literal, with no user name, never a Folio host;</item>
/// <item>only to public addresses: every connection (redirects included) goes through a connect callback that resolves
/// the name itself and refuses loopback, private, link-local, carrier-grade NAT, multicast, reserved and documentation
/// ranges (<see cref="IsPublicAddress"/>), so a document cannot read a local service, also not through DNS rebinding;</item>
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
    private readonly Func<IPAddress, bool> _isAllowedAddress;

    /// <param name="isAllowedAddress">Which addresses may be connected to; default <see cref="IsPublicAddress"/>. Tests only.</param>
    /// <param name="timeout">Default <see cref="DefaultTimeout"/>.</param>
    public RemoteDataFetcher(Func<IPAddress, bool>? isAllowedAddress = null, TimeSpan? timeout = null)
    {
        _isAllowedAddress = isAllowedAddress ?? IsPublicAddress;
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            Credentials = null,
            PreAuthenticate = false,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = ConnectAsync,
        };
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = timeout ?? DefaultTimeout };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Folio", "1.0"));
    }

    /// <summary>
    /// Checks <paramref name="url"/> without any network access: an absolute http or https URL with a host, no user
    /// name and not a Folio virtual host. Returns null when acceptable, else the reason.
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

        string host = parsed.Host.TrimEnd('.').ToLowerInvariant();
        if (host == "folio.invalid" || host.EndsWith(".folio.invalid", StringComparison.Ordinal) || host.EndsWith(".folio-user.invalid", StringComparison.Ordinal)
            || host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return "a local or Folio address";
        }

        uri = parsed;
        return null;
    }

    /// <summary>True for a public unicast address: not loopback, private, link-local, CGNAT, multicast, reserved or documentation.</summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = address.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2))
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                || (b[0] == 203 && b[1] == 0 && b[2] == 113));
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6Loopback) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast || address.IsIPv6UniqueLocal || address.IsIPv6Teredo)
            {
                return false;
            }

            byte[] b = address.GetAddressBytes();
            // 2001:db8::/32 documentation; 64:ff9b::/96 NAT64 carries an IPv4 address: judge that one.
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8)
            {
                return false;
            }

            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b && b.AsSpan(4, 8).IndexOfAnyExcept((byte)0) < 0)
            {
                return IsPublicAddress(new IPAddress(b.AsSpan(12, 4)));
            }

            return true;
        }

        return false;
    }

    /// <summary>Fetches <paramref name="url"/> as text; never throws for a network, HTTP or size problem.</summary>
    public async Task<DataReadResult> FetchTextAsync(string url, CancellationToken cancellationToken = default)
    {
        if (CheckUrl(url, out Uri? uri) is { } problem)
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
            return DataReadResult.Fail(DocumentFileProblem.Refused, $"the data could not be fetched ({e.Message})");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DataReadResult.Fail(DocumentFileProblem.Refused, $"the server did not answer within {_client.Timeout.TotalSeconds:0} s");
        }
    }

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

    /// <summary>Resolves the host itself and connects only to an allowed address (every connection, redirects included).</summary>
    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        DnsEndPoint endPoint = context.DnsEndPoint;
        IPAddress[] addresses = IPAddress.TryParse(endPoint.Host, out IPAddress? literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(endPoint.Host, cancellationToken).ConfigureAwait(false);
        IPAddress[] allowed = Array.FindAll(addresses, a => _isAllowedAddress(a));
        if (allowed.Length == 0)
        {
            throw new HttpRequestException($"{endPoint.Host} is not a public address; Folio does not load chart data from local or private networks");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, endPoint.Port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
