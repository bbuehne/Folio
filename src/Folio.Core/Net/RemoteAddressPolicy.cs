using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Folio.Core.Net;

/// <summary>
/// The one rule for where remote content may go (ADR 0407): the Markdown preview's remote images, the HTML view's remote
/// requests and remote chart data all use it. A request may reach only a public unicast address: never loopback, private
/// (RFC 1918), carrier-grade NAT, link-local, unique-local or site-local IPv6, multicast, reserved, documentation or
/// benchmarking ranges, IPv4-mapped, IPv4-compatible, NAT64 or 6to4 forms of those, or one of this machine's own addresses.
/// </summary>
/// <remarks>
/// Two layers. <see cref="CheckUrl"/> and <see cref="CheckHostName"/> decide without the network (literal addresses in any
/// spelling the URL parser accepts, <c>localhost</c>, <c>.local</c>, single-label names, Folio's own hosts). They are an early
/// refusal only: the decision that counts is <see cref="RemoteAddressGuard"/>, which resolves the name itself, keeps the allowed
/// addresses and connects to exactly those, so no second resolution (DNS rebinding) can change where the bytes go.
/// </remarks>
public static class RemoteAddressPolicy
{
    /// <summary>
    /// Checks an absolute URL without network access: http or https, a DNS or IP host, no user name, a host
    /// <see cref="CheckHostName"/> accepts and, for an IP literal, a public address. Returns null when acceptable, else why not.
    /// </summary>
    public static string? CheckUrl(Uri? uri) => CheckUrl(uri, IsPublicAddress);

    /// <summary><see cref="CheckUrl(Uri?)"/> with another rule for IP literals (<see cref="RemoteAddressGuard"/>; tests).</summary>
    public static string? CheckUrl(Uri? uri, Func<IPAddress, bool> isAllowedAddress)
    {
        ArgumentNullException.ThrowIfNull(isAllowedAddress);
        if (uri is null || !uri.IsAbsoluteUri)
        {
            return "not an absolute URL";
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return "only http and https can be loaded";
        }

        if (uri.UserInfo.Length != 0 || uri.Host.Length == 0 || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return "not a plain http or https URL";
        }

        return CheckHost(HostOf(uri), isAllowedAddress);
    }

    /// <summary>
    /// The host of <paramref name="uri"/> as it is resolved: the IDNA (punycode) form, lower case, without the brackets and
    /// zone of an IPv6 literal and without trailing dots. Full-width and other compatibility forms are already folded
    /// (<c>ＬＯＣＡＬＨＯＳＴ</c> is <c>localhost</c>, <c>１２７.０.０.１</c> is <c>127.0.0.1</c>).
    /// </summary>
    public static string HostOf(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return NormalizeHost(uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost);
    }

    /// <summary>
    /// A host (as in a URL or <see cref="DnsEndPoint.Host"/>) checked without the network. An IP literal (in any form
    /// <see cref="IPAddress.TryParse(string, out IPAddress)"/> reads, so also <c>127.1</c>, <c>0x7f.1</c>, <c>2130706433</c>)
    /// must satisfy <paramref name="isAllowedAddress"/>; a name must pass <see cref="CheckHostName"/>.
    /// </summary>
    public static string? CheckHost(string host, Func<IPAddress, bool> isAllowedAddress)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(isAllowedAddress);
        string name = NormalizeHost(host);
        if (TryParseLiteral(name, out IPAddress? literal))
        {
            return isAllowedAddress(literal) ? null : $"{literal} is not a public address";
        }

        return CheckHostName(name);
    }

    /// <summary>
    /// A host name checked without the network: not empty, not <c>localhost</c> or <c>*.localhost</c>, not a multicast-DNS or
    /// home-network name (<c>*.local</c>, <c>home.arpa</c>, <c>*.internal</c>), not a Folio host (<c>*.folio.invalid</c>,
    /// <c>*.folio-user.invalid</c>), and not a single label (<c>http://router/</c>: such names resolve through the local
    /// network's suffix search, LLMNR or NetBIOS). Returns null when acceptable.
    /// </summary>
    public static string? CheckHostName(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        string name = NormalizeHost(host);
        if (name.Length == 0)
        {
            return "no host";
        }

        if (name == "localhost" || name.EndsWith(".localhost", StringComparison.Ordinal)
            || name == "folio.invalid" || name.EndsWith(".folio.invalid", StringComparison.Ordinal) || name.EndsWith(".folio-user.invalid", StringComparison.Ordinal)
            || name == "local" || name.EndsWith(".local", StringComparison.Ordinal)
            || name == "home.arpa" || name.EndsWith(".home.arpa", StringComparison.Ordinal)
            || name == "internal" || name.EndsWith(".internal", StringComparison.Ordinal))
        {
            return $"{name} is a local or Folio address";
        }

        if (!name.Contains('.', StringComparison.Ordinal))
        {
            return $"{name} is a single-label (local network) name";
        }

        return null;
    }

    /// <summary>
    /// True for a public unicast address. IPv4: not 0/8, 10/8, 100.64/10, 127/8, 169.254/16, 172.16/12, 192.0.0/24, 192.0.2/24,
    /// 192.88.99/24, 192.168/16, 198.18/15, 198.51.100/24, 203.0.113/24, 224/4 or 240/4. IPv6: only global unicast
    /// (<c>2000::/3</c>), and there not Teredo, 2001::/23 protocol assignments, documentation (<c>2001:db8::/32</c>,
    /// <c>3fff::/20</c>), and a 6to4 (<c>2002::/16</c>) address only if its IPv4 address is public. IPv4-mapped and NAT64
    /// (<c>64:ff9b::/96</c>) addresses are judged by their IPv4 address; IPv4-compatible (<c>::a.b.c.d</c>), local-use NAT64
    /// (<c>64:ff9b:1::/48</c>), loopback, unspecified, link-local, site-local, unique-local and multicast never pass.
    /// </summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);
            return IsPublicIPv4(b);
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        Span<byte> v6 = stackalloc byte[16];
        address.TryWriteBytes(v6, out _);

        // 64:ff9b::/96 (well-known NAT64 prefix) carries an IPv4 address: judge that one.
        if (v6[0] == 0x00 && v6[1] == 0x64 && v6[2] == 0xff && v6[3] == 0x9b && v6[4..12].IndexOfAnyExcept((byte)0) < 0)
        {
            return IsPublicIPv4(v6[12..16]);
        }

        // Only 2000::/3 is global unicast. Everything else (::/8 with loopback, unspecified and IPv4-compatible, 64:ff9b:1::/48,
        // 100::/64, fc00::/7, fe80::/10, fec0::/10, ff00::/8, and unassigned space) is refused.
        if ((v6[0] & 0xe0) != 0x20)
        {
            return false;
        }

        // 2001::/23: IETF protocol assignments (Teredo 2001::/32, benchmarking 2001:2::/48, ORCHID 2001:10::/28, ...).
        if (v6[0] == 0x20 && v6[1] == 0x01 && v6[2] < 0x02)
        {
            return false;
        }

        // 2001:db8::/32 and 3fff::/20: documentation.
        if ((v6[0] == 0x20 && v6[1] == 0x01 && v6[2] == 0x0d && v6[3] == 0xb8) || (v6[0] == 0x3f && v6[1] == 0xff && v6[2] < 0x10))
        {
            return false;
        }

        // 2002::/16: 6to4 carries an IPv4 address in bits 16-47.
        if (v6[0] == 0x20 && v6[1] == 0x02)
        {
            return IsPublicIPv4(v6[2..6]);
        }

        return true;
    }

    /// <summary>Lower case, trailing dots removed, IPv6 brackets and zone removed.</summary>
    internal static string NormalizeHost(string host)
    {
        string name = host.Trim();
        if (name.StartsWith('[') && name.EndsWith(']'))
        {
            name = name[1..^1];
        }

        int zone = name.IndexOf('%', StringComparison.Ordinal);
        if (zone >= 0 && name.Contains(':', StringComparison.Ordinal))
        {
            name = name[..zone];
        }

        return name.TrimEnd('.').ToLowerInvariant();
    }

    /// <summary>A host that is an IP literal in any form the platform parser reads (Windows resolves such names as literals too).</summary>
    internal static bool TryParseLiteral(string normalizedHost, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPAddress? address)
    {
        address = null;
        return normalizedHost.Length != 0 && IPAddress.TryParse(normalizedHost, out address);
    }

    private static bool IsPublicIPv4(ReadOnlySpan<byte> b) =>
        !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2))
            || (b[0] == 192 && b[1] == 88 && b[2] == 99)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
            || (b[0] == 198 && b[1] == 51 && b[2] == 100)
            || (b[0] == 203 && b[1] == 0 && b[2] == 113));
}

/// <summary>Why <see cref="RemoteAddressGuard"/> refused a host: a non-public address, a refused name, or no answer in time.</summary>
public sealed class RemoteAddressRefusedException(string message) : HttpRequestException(message);

/// <summary>
/// Resolves a host itself, keeps only allowed addresses and connects to exactly those (ADR 0407). Used as the
/// <see cref="SocketsHttpHandler.ConnectCallback"/> of every Folio HTTP client that fetches on a document's behalf, so every
/// connection, redirects included, is checked at the moment it is made, and nothing resolves the name a second time.
/// </summary>
public sealed class RemoteAddressGuard
{
    /// <summary>How long a name may take to resolve; after that the request is refused.</summary>
    public static readonly TimeSpan DefaultResolveTimeout = TimeSpan.FromSeconds(5);

    private readonly Func<IPAddress, bool> _isAllowedAddress;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;
    private readonly TimeSpan _resolveTimeout;
    private readonly Func<SystemProxySettings> _proxySettings;

    /// <param name="isAllowedAddress">Default: <see cref="RemoteAddressPolicy.IsPublicAddress"/> and not one of this machine's
    /// own addresses (<see cref="MachineAddresses"/>). Tests pass a rule that lets a loopback test server through.</param>
    /// <param name="resolve">Default <see cref="Dns.GetHostAddressesAsync(string, CancellationToken)"/>. Tests pass a fake.</param>
    /// <param name="resolveTimeout">Default <see cref="DefaultResolveTimeout"/>.</param>
    /// <param name="proxySettings">The proxy configuration to honour; default none (every connection direct). The app passes
    /// <see cref="WindowsSystemProxy.Current"/> (<see cref="ForSystem"/>); tests pass fixed settings.</param>
    public RemoteAddressGuard(
        Func<IPAddress, bool>? isAllowedAddress = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null,
        TimeSpan? resolveTimeout = null,
        Func<SystemProxySettings>? proxySettings = null)
    {
        _isAllowedAddress = isAllowedAddress ?? PublicAndNotOwn(MachineAddresses.Current);
        _resolve = resolve ?? Dns.GetHostAddressesAsync;
        _resolveTimeout = resolveTimeout ?? DefaultResolveTimeout;
        _proxySettings = proxySettings ?? (() => SystemProxySettings.None);
    }

    /// <summary>The app's guard: the default address rule and the current user's manual Windows proxy (ADR 0407 addendum).</summary>
    public static RemoteAddressGuard ForSystem() => new(proxySettings: WindowsSystemProxy.Current);

    /// <summary>See <see cref="SystemProxySettings.DirectConnectionNote"/>: why a failed direct connection may have failed.</summary>
    public string? DirectConnectionNote(Uri uri) => _proxySettings().DirectConnectionNote(uri);

    /// <summary>The default rule: public (<see cref="RemoteAddressPolicy.IsPublicAddress"/>) and not one of <paramref name="ownAddresses"/>.</summary>
    public static Func<IPAddress, bool> PublicAndNotOwn(Func<IReadOnlyCollection<IPAddress>> ownAddresses)
    {
        ArgumentNullException.ThrowIfNull(ownAddresses);
        return address =>
        {
            IPAddress plain = Plain(address);
            if (!RemoteAddressPolicy.IsPublicAddress(plain))
            {
                return false;
            }

            foreach (IPAddress own in ownAddresses())
            {
                if (Plain(own).Equals(plain))
                {
                    return false;
                }
            }

            return true;
        };
    }

    /// <summary>True when <paramref name="address"/> may be connected to.</summary>
    public bool IsAllowedAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return _isAllowedAddress(Plain(address));
    }

    /// <summary><see cref="RemoteAddressPolicy.CheckUrl(Uri?, Func{IPAddress, bool})"/> with this guard's address rule.</summary>
    public string? CheckUrl(Uri? uri) => RemoteAddressPolicy.CheckUrl(uri, IsAllowedAddress);

    /// <summary>
    /// The addresses of <paramref name="host"/> that may be connected to: the literal itself, or the allowed subset of what the
    /// name resolves to within the resolve timeout. Throws <see cref="RemoteAddressRefusedException"/> when the name is refused,
    /// does not resolve in time, does not resolve, or resolves only to addresses that are not allowed.
    /// </summary>
    public async Task<IPAddress[]> ResolveAllowedAsync(string host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        string name = RemoteAddressPolicy.NormalizeHost(host);
        if (RemoteAddressPolicy.TryParseLiteral(name, out IPAddress? literal))
        {
            return IsAllowedAddress(literal)
                ? [Plain(literal)]
                : throw new RemoteAddressRefusedException($"{literal} is not a public address; Folio does not load remote content from local or private networks");
        }

        if (RemoteAddressPolicy.CheckHostName(name) is { } problem)
        {
            throw new RemoteAddressRefusedException(problem);
        }

        IPAddress[] addresses;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(_resolveTimeout);
            try
            {
                // WaitAsync bounds the wait even if a resolver ignores cancellation.
                addresses = await _resolve(name, timeout.Token).WaitAsync(_resolveTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is OperationCanceledException or TimeoutException)
            {
                throw new RemoteAddressRefusedException($"{name} did not resolve within {_resolveTimeout.TotalSeconds:0.#} s");
            }
            catch (Exception e) when (e is SocketException or ArgumentException)
            {
                throw new RemoteAddressRefusedException($"{name} could not be resolved ({e.Message})");
            }
        }

        IPAddress[] allowed = Array.ConvertAll(Array.FindAll(addresses, IsAllowedAddress), Plain);
        return allowed.Length != 0
            ? allowed
            : throw new RemoteAddressRefusedException($"{name} is not a public address; Folio does not load remote content from local or private networks");
    }

    /// <summary>
    /// A <see cref="SocketsHttpHandler.ConnectCallback"/>: resolves with <see cref="ResolveAllowedAsync"/> and connects a TCP
    /// socket to one of exactly those addresses, directly or, when a manual proxy applies to the URL, through a CONNECT tunnel
    /// whose target is that address as an IP literal (<see cref="RemoteProxyTunnel"/>), so the proxy resolves nothing.
    /// </summary>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        DnsEndPoint endPoint = context.DnsEndPoint;
        IPAddress[] allowed = await ResolveAllowedAsync(endPoint.Host, cancellationToken).ConfigureAwait(false);
        string scheme = context.InitialRequestMessage.RequestUri?.Scheme ?? Uri.UriSchemeHttps;
        if (_proxySettings().ServerFor(scheme, RemoteAddressPolicy.NormalizeHost(endPoint.Host), endPoint.Port) is { } proxy)
        {
            return await RemoteProxyTunnel.ConnectAsync(proxy, allowed, endPoint.Port, cancellationToken).ConfigureAwait(false);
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

    /// <summary>
    /// A handler that connects only through <see cref="ConnectAsync"/>: no proxy of the handler's own (it would send the name
    /// to the proxy, which would resolve it and bypass the check; a configured proxy is used by <see cref="ConnectAsync"/> as a
    /// tunnel to the checked address instead), no cookies, no credentials, automatic decompression, and redirects followed only when
    /// <paramref name="maxRedirects"/> is above 0 (each hop is a new connection through the same check).
    /// </summary>
    public SocketsHttpHandler CreateHandler(int maxRedirects)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRedirects);
        return new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            Credentials = null,
            PreAuthenticate = false,
            AllowAutoRedirect = maxRedirects > 0,
            MaxAutomaticRedirections = Math.Max(1, maxRedirects),
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = ConnectAsync,
        };
    }

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}

/// <summary>This machine's own unicast addresses (every interface), refreshed at most every few seconds.</summary>
public static class MachineAddresses
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(10);
    private static readonly Lock Gate = new();
    private static IReadOnlyCollection<IPAddress> s_addresses = [];
    private static long s_readAt = long.MinValue;

    /// <summary>The current set; an interface that cannot be read is left out.</summary>
    public static IReadOnlyCollection<IPAddress> Current()
    {
        long now = Environment.TickCount64;
        lock (Gate)
        {
            if (s_readAt != long.MinValue && now - s_readAt < (long)MaxAge.TotalMilliseconds)
            {
                return s_addresses;
            }
        }

        var found = new List<IPAddress>();
        try
        {
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    foreach (UnicastIPAddressInformation unicast in adapter.GetIPProperties().UnicastAddresses)
                    {
                        found.Add(unicast.Address);
                    }
                }
                catch (NetworkInformationException)
                {
                }
            }
        }
        catch (NetworkInformationException)
        {
        }

        lock (Gate)
        {
            s_addresses = found;
            s_readAt = now;
            return s_addresses;
        }
    }
}
