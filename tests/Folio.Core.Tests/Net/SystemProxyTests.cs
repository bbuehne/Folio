using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Folio.Core.Net;
using Xunit;

namespace Folio.Core.Tests.Net;

/// <summary>
/// Remote content through the user's manual Windows proxy (ADR 0407 addendum, folio-qs3): the guard still resolves and checks
/// the name itself and the proxy is only asked to <c>CONNECT</c> to the checked IP literal, so it has nothing to resolve and
/// cannot be steered to another address; the name stays the <c>Host</c> and the TLS server name. A fake CONNECT proxy and
/// loopback servers stand in for the network (127.0.0.1 plays a public address through a test-only rule, ::1 a private one).
/// </summary>
public sealed class SystemProxyTests
{
    private static readonly IReadOnlyList<KeyValuePair<string, string>> NoHeaders = [];

    [Fact]
    public async Task Through_a_proxy_the_CONNECT_target_is_the_checked_address_and_the_name_stays_in_Host()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "via tunnel"));
        using var proxy = new FakeConnectProxy();
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, Guard(proxy, ("pinned.example", ["127.0.0.1"])));

        RemoteFetchResponse response = await fetcher.FetchAsync(Get($"http://pinned.example:{server.Port}/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Equal("via tunnel", Encoding.UTF8.GetString(response.Body!));
        Assert.Equal(new[] { $"127.0.0.1:{server.Port}" }, proxy.Targets);
        Assert.StartsWith("GET /a.png HTTP/1.1", server.Last.Head, StringComparison.Ordinal); // origin form: the proxy is only a tunnel
        Assert.Contains($"Host: pinned.example:{server.Port}", server.Last.Head, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_or_literal_that_is_not_allowed_never_reaches_the_proxy()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "secret"));
        using var proxy = new FakeConnectProxy();
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Pages, Guard(proxy, ("rebind.example", ["::1", "10.0.0.7"])));

        foreach (string url in new[] { $"http://rebind.example:{server.Port}/admin", $"http://[::1]:{server.Port}/admin", "http://10.0.0.7/admin", $"http://localhost:{server.Port}/" })
        {
            RemoteFetchResponse response = await fetcher.FetchAsync(Get(url), TestContext.Current.CancellationToken);
            Assert.Equal(RemoteFetchOutcome.Refused, response.Outcome);
            Assert.Equal(403, response.StatusCode);
        }

        Assert.Equal(0, proxy.Connections);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task A_rebound_answer_through_the_proxy_is_refused_and_the_proxy_only_ever_sees_checked_literals()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "public"));
        using var proxy = new FakeConnectProxy();
        int calls = 0;
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            (_, _) => Task.FromResult(Interlocked.Increment(ref calls) == 1 ? [IPAddress.Loopback] : new[] { IPAddress.IPv6Loopback }),
            proxySettings: () => SystemProxySettings.Parse($"127.0.0.1:{proxy.Port}", null));
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        RemoteFetchResponse first = await fetcher.FetchAsync(Get($"http://flip.example:{server.Port}/a.png"), TestContext.Current.CancellationToken);
        RemoteFetchResponse second = await fetcher.FetchAsync(Get($"http://flip.example:{server.Port}/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Fetched, first.Outcome);
        Assert.Equal(RemoteFetchOutcome.Refused, second.Outcome);
        Assert.Equal(2, calls);
        Assert.Equal(new[] { $"127.0.0.1:{server.Port}" }, proxy.Targets);
        Assert.Equal(1, proxy.Connections);
    }

    [Fact]
    public async Task Https_through_the_proxy_keeps_the_name_as_the_TLS_server_name()
    {
        using var tls = new SniRecordingTlsServer();
        using var proxy = new FakeConnectProxy();
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, Guard(proxy, ("pinned.example", ["127.0.0.1"])));

        RemoteFetchResponse response = await fetcher.FetchAsync(Get($"https://pinned.example:{tls.Port}/a.png"), TestContext.Current.CancellationToken);

        // The test certificate is self-signed, so validation fails after the handshake began: the point is what was asked for.
        Assert.Equal(RemoteFetchOutcome.Failed, response.Outcome);
        Assert.Equal(new[] { $"127.0.0.1:{tls.Port}" }, proxy.Targets);
        Assert.Equal("pinned.example", await tls.ServerName.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_proxy_that_asks_for_credentials_fails_the_request_with_a_clear_reason()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "never"));
        using var proxy = new FakeConnectProxy(refuseWith: "407 Proxy Authentication Required");
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, Guard(proxy, ("pinned.example", ["127.0.0.1"])));

        RemoteFetchResponse response = await fetcher.FetchAsync(Get($"http://pinned.example:{server.Port}/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Failed, response.Outcome);
        Assert.Equal(502, response.StatusCode);
        Assert.Contains("requires sign-in", response.Problem, StringComparison.Ordinal);
        Assert.Contains("does not send proxy credentials", response.Problem, StringComparison.Ordinal);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task An_unreachable_proxy_fails_with_a_clear_reason()
    {
        int closedPort = ClosedPort();
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            RemoteAddressPolicyTests.Resolver(("pinned.example", ["127.0.0.1"])),
            proxySettings: () => SystemProxySettings.Parse($"127.0.0.1:{closedPort}", null));
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        RemoteFetchResponse response = await fetcher.FetchAsync(Get("http://pinned.example:8080/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Failed, response.Outcome);
        Assert.Contains($"the proxy server 127.0.0.1:{closedPort} could not be reached", response.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_on_the_bypass_list_goes_direct_still_to_the_checked_address()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "direct"));
        using var proxy = new FakeConnectProxy();
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            RemoteAddressPolicyTests.Resolver(("pinned.example", ["127.0.0.1"])),
            proxySettings: () => SystemProxySettings.Parse($"127.0.0.1:{proxy.Port}", "<local>;*.example"));
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        RemoteFetchResponse response = await fetcher.FetchAsync(Get($"http://pinned.example:{server.Port}/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Equal(0, proxy.Connections);
    }

    [Fact]
    public async Task With_only_an_automatic_configuration_a_failed_direct_connection_says_Folio_does_not_use_it()
    {
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            RemoteAddressPolicyTests.Resolver(("pinned.example", ["127.0.0.1"])),
            proxySettings: () => SystemProxySettings.Parse(null, null, autoDetect: false, autoConfigUrl: "http://wpad.corp.example/proxy.pac"));
        using var fetcher = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        RemoteFetchResponse response = await fetcher.FetchAsync(Get($"http://pinned.example:{ClosedPort()}/a.png"), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Failed, response.Outcome);
        Assert.Contains("does not use an automatic proxy configuration", response.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("proxy.corp.example:8080", "proxy.corp.example:8080", "proxy.corp.example:8080")]
    [InlineData("http=a.example:1;https=b.example:2", "a.example:1", "b.example:2")]
    [InlineData("https=b.example:2", null, "b.example:2")]
    [InlineData("http=a.example:1; socks=s.example:1080", "a.example:1", null)]
    [InlineData("socks=s.example:1080", null, null)]
    [InlineData("http://p.example:3128", "p.example:3128", "p.example:3128")]
    [InlineData("p.example", "p.example:80", "p.example:80")]
    [InlineData("https://tls-proxy.example:443", null, null)]
    [InlineData("http://user:pw@p.example:1", null, null)]
    [InlineData("10.0.0.1:3128", "10.0.0.1:3128", "10.0.0.1:3128")]
    [InlineData("[fd00::1]:3128", "[fd00::1]:3128", "[fd00::1]:3128")]
    [InlineData("", null, null)]
    [InlineData(null, null, null)]
    public void The_windows_proxy_string_is_read_per_scheme(string? text, string? http, string? https)
    {
        SystemProxySettings settings = SystemProxySettings.Parse(text, null);
        Assert.Equal(http, settings.Http?.ToString());
        Assert.Equal(https, settings.Https?.ToString());
        Assert.False(settings.Automatic);
    }

    [Theory]
    [InlineData("intranet", 80, true)]
    [InlineData("a.corp.example", 443, true)]
    [InlineData("A.CORP.EXAMPLE.", 443, true)]
    [InlineData("corp.example", 443, false)]
    [InlineData("host.example", 8443, true)]
    [InlineData("host.example", 443, false)]
    [InlineData("10.1.2.3", 443, true)]
    [InlineData("public.example", 443, false)]
    public void The_bypass_list_matches_names_patterns_and_ports(string host, int port, bool bypassed)
    {
        SystemProxySettings settings = SystemProxySettings.Parse("p.example:1", "<local>;*.corp.example; 10.*,https://host.example:8443");
        Assert.Equal(bypassed, settings.IsBypassed(host, port));
        Assert.Equal(bypassed ? null : "p.example:1", settings.ServerFor("https", host, port)?.ToString());
    }

    [Fact]
    public void Automatic_configuration_is_noted_but_not_used()
    {
        Assert.True(SystemProxySettings.Parse(null, null, autoDetect: true).Automatic);
        Assert.True(SystemProxySettings.Parse(null, null, autoConfigUrl: "http://wpad/wpad.dat").Automatic);
        var uri = new Uri("https://example.com/a.png");
        Assert.NotNull(SystemProxySettings.Parse(null, null, autoDetect: true).DirectConnectionNote(uri));
        Assert.Null(SystemProxySettings.Parse("p.example:1", null, autoDetect: true).DirectConnectionNote(uri)); // the manual proxy is used
        Assert.Null(SystemProxySettings.Parse(null, null).DirectConnectionNote(uri));
        Assert.Null(SystemProxySettings.None.ServerFor("https", "example.com", 443));
    }

    [Fact]
    public void The_CONNECT_request_names_only_the_address_literal()
    {
        Assert.Equal(
            "CONNECT 93.184.215.14:443 HTTP/1.1\r\nHost: 93.184.215.14:443\r\nUser-Agent: Folio/1.0\r\n\r\n",
            RemoteProxyTunnel.ConnectRequest(new IPEndPoint(IPAddress.Parse("93.184.215.14"), 443)));
        Assert.StartsWith("CONNECT [2606:2800:21f:cb07:6820:80da:af6b:8b2c]:443 HTTP/1.1\r\n", RemoteProxyTunnel.ConnectRequest(new IPEndPoint(IPAddress.Parse("2606:2800:21f:cb07:6820:80da:af6b:8b2c"), 443)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_apps_guard_reads_the_system_settings_without_failing()
    {
        // Reads the real current-user settings (read only); whatever they are, the call answers.
        Assert.NotNull(WindowsSystemProxy.Current());
        Assert.NotNull(RemoteAddressGuard.ForSystem());
    }

    private static RemoteAddressGuard Guard(FakeConnectProxy proxy, params (string Host, string[] Addresses)[] names) =>
        new(a => a.Equals(IPAddress.Loopback), RemoteAddressPolicyTests.Resolver(names), proxySettings: () => SystemProxySettings.Parse($"127.0.0.1:{proxy.Port}", null));

    private static RemoteFetchRequest Get(string url) => new("GET", url, NoHeaders);

    private static int ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// An HTTP CONNECT proxy on loopback. Records each CONNECT target; opens the tunnel only to an IP literal (a name would mean
    /// the proxy resolves it, which the tests must show never happens) or answers <c>refuseWith</c>.
    /// </summary>
    private sealed class FakeConnectProxy : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly string? _refuseWith;
        private readonly List<string> _targets = [];
        private int _connections;

        public FakeConnectProxy(string? refuseWith = null)
        {
            _refuseWith = refuseWith;
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Connections => Volatile.Read(ref _connections);

        public string[] Targets
        {
            get
            {
                lock (_targets)
                {
                    return [.. _targets];
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }

        private async Task LoopAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                Interlocked.Increment(ref _connections);
                _ = Task.Run(() => ServeAsync(client));
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    NetworkStream stream = client.GetStream();
                    var head = new List<byte>();
                    byte[] one = new byte[1];
                    while (head.Count < 4 || !(head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
                    {
                        if (await stream.ReadAsync(one) == 0)
                        {
                            return;
                        }

                        head.Add(one[0]);
                    }

                    string[] request = Encoding.ASCII.GetString([.. head]).Split("\r\n")[0].Split(' ');
                    string target = request.Length == 3 && request[0] == "CONNECT" ? request[1] : "(not CONNECT) " + string.Join(' ', request);
                    lock (_targets)
                    {
                        _targets.Add(target);
                    }

                    if (_refuseWith is not null || !IPEndPoint.TryParse(target, out IPEndPoint? endPoint))
                    {
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {_refuseWith ?? "502 Bad Gateway"}\r\nContent-Length: 0\r\n\r\n"));
                        return;
                    }

                    using var upstream = new TcpClient(endPoint.AddressFamily);
                    await upstream.ConnectAsync(endPoint);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection established\r\n\r\n"));
                    NetworkStream up = upstream.GetStream();
                    Task a = stream.CopyToAsync(up);
                    Task b = up.CopyToAsync(stream);
                    await Task.WhenAny(a, b);
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
                {
                }
            }
        }
    }

    /// <summary>A TLS server on loopback that records the server name (SNI) the client asked for.</summary>
    private sealed class SniRecordingTlsServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly TaskCompletionSource<string> _serverName = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly X509Certificate2 _certificate = SelfSigned();

        public SniRecordingTlsServer()
        {
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Task<string> ServerName => _serverName.Task;

        public void Dispose()
        {
            _listener.Stop();
            _certificate.Dispose();
        }

        private async Task ServeAsync()
        {
            try
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync();
                await using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificateSelectionCallback = (_, name) =>
                    {
                        _serverName.TrySetResult(name ?? "(none)");
                        return _certificate;
                    },
                });
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or System.Security.Authentication.AuthenticationException)
            {
                _serverName.TrySetResult(_serverName.Task.IsCompleted ? _serverName.Task.Result : "(handshake failed: " + e.Message + ")");
            }
        }

        private static X509Certificate2 SelfSigned()
        {
            using RSA key = RSA.Create(2048);
            var request = new CertificateRequest("CN=pinned.example", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
            // SChannel needs a key it can use: round-trip through PKCS#12.
            return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
        }
    }
}
