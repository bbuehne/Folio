using System.Net;
using System.Net.Sockets;
using System.Text;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// Remote chart data (folio-7aq.20, ADR 0310): URL rules, the public-address rule (no local or private network, checked
/// at connect time so redirects and DNS cannot get around it), the size cap, and a real fetch from a loopback server that
/// a test-only address rule lets through.
/// </summary>
public sealed class RemoteDataFetcherTests
{
    [Theory]
    [InlineData("https://example.com/data.csv")]
    [InlineData("http://example.com/data.json?x=1")]
    [InlineData("https://93.184.215.14/data.csv")]
    [InlineData("https://[2606:2800:21f:cb07:6820:80da:af6b:8b2c]/d.json")]
    public void Accepts_plain_http_and_https_urls(string url)
    {
        Assert.Null(RemoteDataFetcher.CheckUrl(url, out Uri? uri));
        Assert.NotNull(uri);
    }

    [Theory]
    [InlineData("data.csv")]
    [InlineData("../x.csv")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/csv,a%0A1")]
    [InlineData("ftp://example.com/x.csv")]
    [InlineData("https://user:pw@example.com/x.csv")]
    [InlineData("https://user@example.com/x.csv")]
    [InlineData("https://app.folio.invalid/x.csv")]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/x.csv")]
    [InlineData("https://localhost/x.csv")]
    [InlineData("http://foo.localhost:8080/x.csv")]
    [InlineData("")]
    public void Refuses_everything_else(string url)
    {
        Assert.NotNull(RemoteDataFetcher.CheckUrl(url, out _));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.0.9")]
    [InlineData("0.0.0.0")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("192.0.2.1")]
    [InlineData("198.18.0.1")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:192.168.0.1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("2001:db8::1")]
    public void Local_private_and_reserved_addresses_are_not_public(string address)
    {
        Assert.False(RemoteDataFetcher.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("93.184.215.14")]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("2606:4700::1111")]
    [InlineData("::ffff:8.8.8.8")]
    public void Public_addresses_are_public(string address)
    {
        Assert.True(RemoteDataFetcher.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Fact]
    public async Task A_loopback_server_is_refused_before_any_byte_is_sent()
    {
        using var server = new TinyHttpServer(_ => Response(200, "a\n1\n"));
        using var fetcher = new RemoteDataFetcher();
        DataReadResult result = await fetcher.FetchTextAsync($"http://127.0.0.1:{server.Port}/data.csv", TestContext.Current.CancellationToken);
        Assert.False(result.IsRead);
        Assert.Contains("not a public address", result.Reason, StringComparison.Ordinal);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task A_redirect_to_a_private_address_is_refused_at_connect_time()
    {
        using var target = new TinyHttpServer(_ => Response(200, "secret"), IPAddress.IPv6Loopback);
        using var start = new TinyHttpServer(_ => $"HTTP/1.1 302 Found\r\nLocation: http://[::1]:{target.Port}/x.csv\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        // Only 127.0.0.1 (the first server) counts as allowed here; the redirect target ::1 (listening) does not.
        using var fetcher = new RemoteDataFetcher(a => a.Equals(IPAddress.Loopback));
        DataReadResult result = await fetcher.FetchTextAsync($"http://127.0.0.1:{start.Port}/data.csv", TestContext.Current.CancellationToken);
        Assert.False(result.IsRead);
        Assert.Equal(1, start.Requests);
        Assert.Equal(0, target.Requests);
    }

    [Fact]
    public async Task Fetches_text_from_an_allowed_server_with_its_charset()
    {
        using var server = new TinyHttpServer(_ => Response(200, "a,b\n\u00e9,1\n", "text/csv; charset=utf-8"));
        using var fetcher = new RemoteDataFetcher(_ => true);
        DataReadResult result = await fetcher.FetchTextAsync($"http://127.0.0.1:{server.Port}/data.csv", TestContext.Current.CancellationToken);
        Assert.True(result.IsRead, result.Reason);
        Assert.Equal("a,b\n\u00e9,1\n", result.Text);
        Assert.DoesNotContain("Cookie", server.LastRequest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Authorization", server.LastRequest, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("GET /data.csv ", server.LastRequest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_http_error_and_an_oversize_answer_are_reported()
    {
        using var missing = new TinyHttpServer(_ => Response(404, "no"));
        using var big = new TinyHttpServer(_ => $"HTTP/1.1 200 OK\r\nContent-Length: {DocumentDataFiles.MaxFileBytes + 1}\r\nConnection: close\r\n\r\n");
        using var fetcher = new RemoteDataFetcher(_ => true);
        DataReadResult notFound = await fetcher.FetchTextAsync($"http://127.0.0.1:{missing.Port}/x.csv", TestContext.Current.CancellationToken);
        Assert.Equal(DocumentFileProblem.NotFound, notFound.Problem);
        Assert.Contains("404", notFound.Reason, StringComparison.Ordinal);
        DataReadResult tooLarge = await fetcher.FetchTextAsync($"http://127.0.0.1:{big.Port}/x.csv", TestContext.Current.CancellationToken);
        Assert.Equal(DocumentFileProblem.TooLarge, tooLarge.Problem);
    }

    [Fact]
    public async Task A_slow_server_times_out()
    {
        using var slow = new TinyHttpServer(_ =>
        {
            Thread.Sleep(3000);
            return Response(200, "late");
        });
        using var fetcher = new RemoteDataFetcher(_ => true, TimeSpan.FromMilliseconds(500));
        DataReadResult result = await fetcher.FetchTextAsync($"http://127.0.0.1:{slow.Port}/x.csv", TestContext.Current.CancellationToken);
        Assert.False(result.IsRead);
        Assert.Contains("did not answer", result.Reason, StringComparison.Ordinal);
    }

    private static string Response(int status, string body, string contentType = "text/plain")
    {
        int length = Encoding.UTF8.GetByteCount(body);
        return $"HTTP/1.1 {status} X\r\nContent-Type: {contentType}\r\nContent-Length: {length}\r\nConnection: close\r\n\r\n{body}";
    }

    /// <summary>A one-request-per-connection HTTP/1.1 server on a loopback port, answering with a canned response.</summary>
    private sealed class TinyHttpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Func<string, string> _answer;
        private readonly CancellationTokenSource _stop = new();
        private int _requests;

        public TinyHttpServer(Func<string, string> answer, IPAddress? address = null)
        {
            _answer = answer;
            _listener = new TcpListener(address ?? IPAddress.Loopback, 0);
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Requests => Volatile.Read(ref _requests);

        public string LastRequest { get; private set; } = "";

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }

        private async Task LoopAsync()
        {
            while (!_stop.IsCancellationRequested)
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

                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        try
                        {
                            NetworkStream stream = client.GetStream();
                            var request = new StringBuilder();
                            byte[] buffer = new byte[4096];
                            while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                            {
                                int read = await stream.ReadAsync(buffer);
                                if (read == 0)
                                {
                                    return;
                                }

                                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                            }

                            LastRequest = request.ToString();
                            Interlocked.Increment(ref _requests);
                            await stream.WriteAsync(Encoding.UTF8.GetBytes(_answer(LastRequest)));
                        }
                        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
                        {
                        }
                    }
                });
            }
        }
    }
}
