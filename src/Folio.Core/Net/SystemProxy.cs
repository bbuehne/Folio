using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Folio.Core.Net;

/// <summary>An HTTP proxy server (host name or literal, and port) that remote content is tunnelled through (ADR 0407, folio-qs3).</summary>
public sealed record ProxyServer(string Host, int Port)
{
    public override string ToString() => Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]:{Port}" : $"{Host}:{Port}";
}

/// <summary>
/// The manual proxy part of the Windows Internet settings ("Use a proxy server": per-scheme servers and the bypass list), plus
/// whether automatic configuration (WPAD auto-detect or a PAC script) is on. Folio uses only the manual servers, and only as a
/// CONNECT tunnel to an address it checked itself (<see cref="RemoteProxyTunnel"/>); an automatic configuration is not
/// evaluated (ADR 0407 addendum).
/// </summary>
public sealed record SystemProxySettings
{
    private const string AutomaticNoteText =
        "Windows is set to find its proxy automatically (PAC script or auto-detect); Folio does not use an automatic proxy "
        + "configuration for remote content. Set a proxy server manually in Windows proxy settings to load remote content through it";

    /// <summary>No proxy: every connection goes directly to the checked address.</summary>
    public static SystemProxySettings None { get; } = new();

    /// <summary>The proxy for http URLs, or null for a direct connection.</summary>
    public ProxyServer? Http { get; init; }

    /// <summary>The proxy for https URLs, or null for a direct connection.</summary>
    public ProxyServer? Https { get; init; }

    /// <summary>The bypass list entries (<c>&lt;local&gt;</c>, host patterns with <c>*</c>, optionally with a port).</summary>
    public IReadOnlyList<string> Bypass { get; init; } = [];

    /// <summary>Windows also has automatic detection or a PAC script configured (not used by Folio).</summary>
    public bool Automatic { get; init; }

    /// <summary>
    /// Reads the WinINet / WinHTTP form: <paramref name="proxy"/> is <c>host:port</c> for every scheme or a list such as
    /// <c>http=host:port;https=host:port;socks=...</c> (a scheme without an entry goes direct; <c>socks</c> is not used);
    /// <paramref name="bypass"/> is separated by <c>;</c>, whitespace or commas. A malformed entry is left out.
    /// </summary>
    public static SystemProxySettings Parse(string? proxy, string? bypass, bool autoDetect = false, string? autoConfigUrl = null)
    {
        ProxyServer? http = null;
        ProxyServer? https = null;
        foreach (string raw in Split(proxy))
        {
            int equals = raw.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
            {
                // One server for every scheme.
                ProxyServer? all = ParseServer(raw);
                http ??= all;
                https ??= all;
                continue;
            }

            string scheme = raw[..equals].Trim().ToLowerInvariant();
            ProxyServer? server = ParseServer(raw[(equals + 1)..]);
            if (scheme == "http")
            {
                http = server;
            }
            else if (scheme == "https")
            {
                https = server;
            }
        }

        return new SystemProxySettings
        {
            Http = http,
            Https = https,
            Bypass = [.. Split(bypass)],
            Automatic = autoDetect || !string.IsNullOrWhiteSpace(autoConfigUrl),
        };
    }

    /// <summary>The proxy to tunnel a connection to <paramref name="host"/>:<paramref name="port"/> through, or null for direct.</summary>
    public ProxyServer? ServerFor(string scheme, string host, int port)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        ArgumentNullException.ThrowIfNull(host);
        ProxyServer? server = scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? Https
            : scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ? Http
            : null;
        return server is not null && !IsBypassed(host, port) ? server : null;
    }

    /// <summary>
    /// A line to add to a failed direct connection's reason when Windows uses an automatic proxy configuration and no manual
    /// server applies to <paramref name="uri"/> (the failure may be the network requiring that proxy); otherwise null.
    /// </summary>
    public string? DirectConnectionNote(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return Automatic && ServerFor(uri.Scheme, RemoteAddressPolicy.HostOf(uri), uri.Port) is null ? AutomaticNoteText : null;
    }

    /// <summary>True when the bypass list sends <paramref name="host"/>:<paramref name="port"/> direct.</summary>
    public bool IsBypassed(string host, int port)
    {
        string name = host.TrimEnd('.').ToLowerInvariant();
        foreach (string raw in Bypass)
        {
            string entry = raw.Trim().ToLowerInvariant();
            if (entry == "<local>")
            {
                // WinINet: names without a period (Folio refuses those anyway, RemoteAddressPolicy.CheckHostName).
                if (!name.Contains('.', StringComparison.Ordinal) && !name.Contains(':', StringComparison.Ordinal))
                {
                    return true;
                }

                continue;
            }

            if (entry.StartsWith("http://", StringComparison.Ordinal))
            {
                entry = entry["http://".Length..];
            }
            else if (entry.StartsWith("https://", StringComparison.Ordinal))
            {
                entry = entry["https://".Length..];
            }

            string pattern = entry;
            int? entryPort = null;
            int colon = entry.LastIndexOf(':');
            if (colon > 0 && entry.IndexOf(':', StringComparison.Ordinal) == colon
                && int.TryParse(entry.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int p))
            {
                pattern = entry[..colon];
                entryPort = p;
            }

            pattern = pattern.Trim('[', ']');
            if ((entryPort is null || entryPort == port) && Glob(pattern, name.Trim('[', ']')))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> Split(string? list) =>
        string.IsNullOrWhiteSpace(list)
            ? []
            : list.Split([';', ' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static ProxyServer? ParseServer(string text)
    {
        string value = text.Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = "http://" + value;
        }

        // An https:// or socks:// proxy is not an HTTP CONNECT proxy Folio speaks to; only plain http:// proxies are used.
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttp || uri.Host.Length == 0
            || uri.UserInfo.Length != 0 || uri.AbsolutePath.Length > 1)
        {
            return null;
        }

        // WinINet's default proxy port is 80; Uri gives 80 for http:// without a port.
        return new ProxyServer(uri.IdnHost.Trim('[', ']'), uri.Port);
    }

    private static bool Glob(string pattern, string text)
    {
        // '*' matches any run of characters; everything else literally, case already folded.
        int p = 0, t = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                mark = t;
            }
            else if (p < pattern.Length && pattern[p] == text[t])
            {
                p++;
                t++;
            }
            else if (star >= 0)
            {
                p = star + 1;
                t = ++mark;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}

/// <summary>
/// The current user's Windows proxy settings (<c>WinHttpGetIEProxyConfigForCurrentUser</c>: the settings of the active
/// connection), re-read at most every few seconds. On other systems, or when nothing can be read, <see cref="SystemProxySettings.None"/>.
/// </summary>
public static partial class WindowsSystemProxy
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(10);
    private static readonly Lock Gate = new();
    private static SystemProxySettings s_settings = SystemProxySettings.None;
    private static long s_readAt = long.MinValue;

    /// <summary>The current settings (cached for up to 10 s).</summary>
    public static SystemProxySettings Current()
    {
        long now = Environment.TickCount64;
        lock (Gate)
        {
            if (s_readAt != long.MinValue && now - s_readAt < (long)MaxAge.TotalMilliseconds)
            {
                return s_settings;
            }
        }

        SystemProxySettings read = OperatingSystem.IsWindows() ? Read() : SystemProxySettings.None;
        lock (Gate)
        {
            s_settings = read;
            s_readAt = now;
            return s_settings;
        }
    }

    [SupportedOSPlatform("windows")]
    private static SystemProxySettings Read()
    {
        var config = default(IeProxyConfig);
        if (!WinHttpGetIEProxyConfigForCurrentUser(ref config))
        {
            return SystemProxySettings.None; // ERROR_FILE_NOT_FOUND: no settings at all
        }

        try
        {
            return SystemProxySettings.Parse(
                Marshal.PtrToStringUni(config.Proxy),
                Marshal.PtrToStringUni(config.ProxyBypass),
                config.AutoDetect != 0,
                Marshal.PtrToStringUni(config.AutoConfigUrl));
        }
        finally
        {
            // The caller frees the three strings with GlobalFree (winhttp.h, WinHttpGetIEProxyConfigForCurrentUser).
            Free(config.AutoConfigUrl);
            Free(config.Proxy);
            Free(config.ProxyBypass);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void Free(nint text)
    {
        if (text != 0)
        {
            GlobalFree(text);
        }
    }

    /// <summary>WINHTTP_CURRENT_USER_IE_PROXY_CONFIG (winhttp.h).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct IeProxyConfig
    {
        public int AutoDetect;
        public nint AutoConfigUrl;
        public nint Proxy;
        public nint ProxyBypass;
    }

    [LibraryImport("winhttp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    [SupportedOSPlatform("windows")]
    private static partial bool WinHttpGetIEProxyConfigForCurrentUser(ref IeProxyConfig config);

    [LibraryImport("kernel32.dll")]
    [SupportedOSPlatform("windows")]
    private static partial nint GlobalFree(nint memory);
}

/// <summary>Raised when the configured proxy cannot be reached or does not open the tunnel; the request fails (502).</summary>
public sealed class RemoteProxyTunnelException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>
/// Opens a connection to a checked address through an HTTP proxy with <c>CONNECT</c> (ADR 0407 addendum, folio-qs3). The
/// CONNECT target is always an IP literal the <see cref="RemoteAddressGuard"/> allowed, never the name: the proxy has nothing
/// to resolve, so it cannot be steered to a different (local) address. TLS (with the name as SNI and for the certificate) and
/// the <c>Host</c> header are the HTTP handler's, on top of the returned stream, exactly as for a direct connection.
/// </summary>
public static class RemoteProxyTunnel
{
    private const int MaxResponseHeadBytes = 16 * 1024;

    /// <summary>The CONNECT request for <paramref name="target"/> (IPv6 in brackets), as sent.</summary>
    public static string ConnectRequest(IPEndPoint target)
    {
        ArgumentNullException.ThrowIfNull(target);
        string authority = target.ToString(); // "a.b.c.d:port" or "[v6]:port"
        return $"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\nUser-Agent: Folio/1.0\r\n\r\n";
    }

    /// <summary>
    /// Tries the addresses in order: a new connection to <paramref name="proxy"/> for each, a CONNECT to that address, and
    /// the first tunnel the proxy opens (any 2xx) is returned. Throws <see cref="RemoteProxyTunnelException"/> when none opens.
    /// </summary>
    public static async ValueTask<Stream> ConnectAsync(ProxyServer proxy, IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proxy);
        ArgumentNullException.ThrowIfNull(addresses);
        if (addresses.Count == 0)
        {
            throw new ArgumentException("No address to connect to.", nameof(addresses));
        }

        RemoteProxyTunnelException? last = null;
        foreach (IPAddress address in addresses)
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            NetworkStream? stream = null;
            try
            {
                try
                {
                    // The proxy is the user's own configured server (often on a private address): it is not the remote
                    // content's address and is not judged by the public-address rule.
                    await socket.ConnectAsync(new DnsEndPoint(proxy.Host, proxy.Port), cancellationToken).ConfigureAwait(false);
                }
                catch (SocketException e)
                {
                    throw new RemoteProxyTunnelException($"the proxy server {proxy} could not be reached ({e.Message})", e);
                }

                stream = new NetworkStream(socket, ownsSocket: true);
                byte[] request = Encoding.ASCII.GetBytes(ConnectRequest(new IPEndPoint(address, port)));
                await stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);
                string statusLine = await ReadHeadAsync(stream, proxy, cancellationToken).ConfigureAwait(false);
                int status = StatusOf(statusLine);
                if (status is >= 200 and < 300)
                {
                    return stream;
                }

                string reason = statusLine.Length > 120 ? statusLine[..120] : statusLine;
                last = new RemoteProxyTunnelException(status == 407
                    ? $"the proxy server {proxy} requires sign-in ({reason}); Folio does not send proxy credentials"
                    : $"the proxy server {proxy} did not open a tunnel to {address} ({reason})");
                await stream.DisposeAsync().ConfigureAwait(false);
                if (status == 407)
                {
                    break; // the same for every address
                }
            }
            catch (RemoteProxyTunnelException e)
            {
                last = e;
                Dispose(stream, socket);
            }
            catch
            {
                Dispose(stream, socket);
                throw;
            }
        }

        throw last ?? new RemoteProxyTunnelException($"the proxy server {proxy} did not open a tunnel");
    }

    private static void Dispose(NetworkStream? stream, Socket socket)
    {
        if (stream is not null)
        {
            stream.Dispose();
        }
        else
        {
            socket.Dispose();
        }
    }

    /// <summary>Reads the proxy's answer head byte by byte (nothing after it is consumed) and returns its status line.</summary>
    private static async Task<string> ReadHeadAsync(NetworkStream stream, ProxyServer proxy, CancellationToken cancellationToken)
    {
        var head = new List<byte>(256);
        byte[] one = new byte[1];
        while (true)
        {
            int read = await stream.ReadAsync(one, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new RemoteProxyTunnelException($"the proxy server {proxy} closed the connection before answering CONNECT");
            }

            head.Add(one[0]);
            int n = head.Count;
            if (n >= 4 && head[n - 4] == '\r' && head[n - 3] == '\n' && head[n - 2] == '\r' && head[n - 1] == '\n')
            {
                break;
            }

            if (n > MaxResponseHeadBytes)
            {
                throw new RemoteProxyTunnelException($"the proxy server {proxy} sent an answer head longer than {MaxResponseHeadBytes / 1024} KiB");
            }
        }

        string text = Encoding.Latin1.GetString(head.ToArray());
        int end = text.IndexOf("\r\n", StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }

    private static int StatusOf(string statusLine)
    {
        // "HTTP/1.1 200 Connection established"
        string[] parts = statusLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0].StartsWith("HTTP/", StringComparison.Ordinal)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int status)
            ? status
            : -1;
    }
}
