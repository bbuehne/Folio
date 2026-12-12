using System.Net;
using System.Net.Sockets;
using System.Text;
using Folio.Core.Net;
using Xunit;

namespace Folio.Core.Tests.Net;

/// <summary>
/// The host-side fetch of remote preview content (ADR 0407): local addresses are refused before a byte is sent, also when a
/// public-looking name resolves to them; the connection goes to the address that was checked, so a second, different answer
/// (DNS rebinding) cannot redirect it; headers, bodies, redirects, size and time limits. Loopback servers stand in for the
/// network, reached only through a test-only address rule or a fake resolver.
/// </summary>
public sealed class RemoteResourceProxyTests
{
    private static readonly IReadOnlyList<KeyValuePair<string, string>> NoHeaders = [];

    [Fact]
    public async Task A_loopback_literal_is_refused_before_any_byte_is_sent()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "secret"));
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Images);
        foreach (string url in new[] { $"http://127.0.0.1:{server.Port}/x.png", $"http://127.1:{server.Port}/x.png", $"http://2130706433:{server.Port}/x.png", $"http://[::ffff:127.0.0.1]:{server.Port}/x.png", $"http://localhost:{server.Port}/x.png" })
        {
            RemoteFetchResponse response = await proxy.FetchAsync(Get(url), TestContext.Current.CancellationToken);
            Assert.Equal(RemoteFetchOutcome.Refused, response.Outcome);
            Assert.Equal(403, response.StatusCode);
            Assert.Null(response.Body);
        }

        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task A_public_name_that_resolves_to_loopback_is_refused_before_any_byte_is_sent()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "secret"));
        var guard = new RemoteAddressGuard(resolve: RemoteAddressPolicyTests.Resolver(("rebind.example", ["127.0.0.1"])));
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Pages, guard);
        RemoteFetchResponse response = await proxy.FetchAsync(Get($"http://rebind.example:{server.Port}/admin"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Refused, response.Outcome);
        Assert.Equal(403, response.StatusCode);
        Assert.Contains("not a public address", response.Problem, StringComparison.Ordinal);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task The_connection_goes_to_the_checked_address_and_a_rebound_answer_is_refused()
    {
        // The name first resolves to an allowed address (127.0.0.1 stands in for a public one here), then to one that is not
        // (::1, with a server listening on the same port when it is free). Each connection resolves once and connects to exactly what it checked.
        using var allowed = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "public"));
        int port = allowed.Port;
        using var otherOnSamePort = TryListen(IPAddress.IPv6Loopback, port, _ => LoopbackHttpServer.Response(200, "private"));
        int calls = 0;
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            (host, _) => Task.FromResult(Interlocked.Increment(ref calls) == 1 ? [IPAddress.Loopback] : new[] { IPAddress.IPv6Loopback }));
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        RemoteFetchResponse first = await proxy.FetchAsync(Get($"http://flip.example:{port}/a.png"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, first.Outcome);
        Assert.Equal("public", Encoding.UTF8.GetString(first.Body!));

        RemoteFetchResponse second = await proxy.FetchAsync(Get($"http://flip.example:{port}/a.png"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Refused, second.Outcome);
        Assert.Equal(2, calls);
        Assert.Equal(1, allowed.Requests);
        Assert.Equal(0, otherOnSamePort?.Requests ?? 0);
    }

    [Fact]
    public async Task Requests_are_forwarded_without_cookies_credentials_or_conditionals_and_answers_without_cookies()
    {
        using var server = new LoopbackHttpServer(_ =>
            "HTTP/1.1 206 Partial Content\r\nContent-Type: image/png\r\nContent-Range: bytes 0-3/10\r\nSet-Cookie: track=1\r\n"
            + "Cache-Control: max-age=60\r\nAccess-Control-Allow-Origin: *\r\nContent-Length: 4\r\nConnection: close\r\n\r\nPNG!");
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Pages, LoopbackOnly());
        var headers = new List<KeyValuePair<string, string>>
        {
            new("Accept", "image/*"),
            new("Range", "bytes=0-3"),
            new("X-Page", "yes"),
            new("Cookie", "session=1"),
            new("Authorization", "Bearer secret"),
            new("Referer", "https://doc.folio-user.invalid/page.html"),
            new("If-None-Match", "\"abc\""),
            new("Proxy-Authorization", "Basic x"),
            new("User-Agent", "Mozilla/5.0 Test"),
        };
        RemoteFetchResponse response = await proxy.FetchAsync(new RemoteFetchRequest("GET", $"http://127.0.0.1:{server.Port}/a.png", headers), TestContext.Current.CancellationToken);

        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Equal(206, response.StatusCode);
        Assert.Equal("PNG!", Encoding.ASCII.GetString(response.Body!));
        Assert.Equal("image/png", response.Header("Content-Type"));
        Assert.Equal("bytes 0-3/10", response.Header("Content-Range"));
        Assert.Equal("*", response.Header("Access-Control-Allow-Origin"));
        Assert.Null(response.Header("Set-Cookie"));
        Assert.Null(response.Header("Content-Length"));
        Assert.Equal("connect-src https: http: data: blob:", response.Header("Content-Security-Policy"));
        Assert.DoesNotContain("\r\n\r\n", response.HeadersText, StringComparison.Ordinal);

        string sent = server.Last.Head;
        Assert.StartsWith("GET /a.png HTTP/1.1", sent, StringComparison.Ordinal);
        Assert.Contains("Range: bytes=0-3", sent, StringComparison.Ordinal);
        Assert.Contains("X-Page: yes", sent, StringComparison.Ordinal);
        Assert.Contains("User-Agent: Mozilla/5.0 Test", sent, StringComparison.Ordinal);
        foreach (string dropped in new[] { "Cookie", "Authorization", "Referer", "If-None-Match", "Proxy-Authorization" })
        {
            Assert.DoesNotContain(dropped + ":", sent, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_page_may_post_but_an_image_may_only_get()
    {
        using var server = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "ok"));
        using var pages = new RemoteResourceProxy(RemoteProxyOptions.Pages, LoopbackOnly());
        byte[] body = Encoding.UTF8.GetBytes("{\"a\":1}");
        RemoteFetchResponse posted = await pages.FetchAsync(
            new RemoteFetchRequest("POST", $"http://127.0.0.1:{server.Port}/api", [new("Content-Type", "application/json")], body),
            TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, posted.Outcome);
        Assert.Equal(body, server.Last.Body);
        Assert.Contains("Content-Type: application/json", server.Last.Head, StringComparison.Ordinal);

        using var images = new RemoteResourceProxy(RemoteProxyOptions.Images, LoopbackOnly());
        RemoteFetchResponse refused = await images.FetchAsync(new RemoteFetchRequest("POST", $"http://127.0.0.1:{server.Port}/api", NoHeaders, body), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Refused, refused.Outcome);
        Assert.Equal(1, server.Requests);

        var small = new RemoteProxyOptions { AllowedMethods = RemoteProxyOptions.Methods("POST"), MaxRequestBytes = 4 };
        using var limited = new RemoteResourceProxy(small, LoopbackOnly());
        RemoteFetchResponse tooBig = await limited.FetchAsync(new RemoteFetchRequest("POST", $"http://127.0.0.1:{server.Port}/api", NoHeaders, body), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.TooLarge, tooBig.Outcome);
        Assert.Equal(413, tooBig.StatusCode);
        Assert.Equal(1, server.Requests);
    }

    [Fact]
    public async Task A_page_redirect_is_passed_back_so_the_view_asks_again_through_its_filter()
    {
        using var target = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "target"));
        using var start = new LoopbackHttpServer(_ => $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{target.Port}/b\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Pages, LoopbackOnly());
        RemoteFetchResponse response = await proxy.FetchAsync(Get($"http://127.0.0.1:{start.Port}/a"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Equal(302, response.StatusCode);
        Assert.Equal($"http://127.0.0.1:{target.Port}/b", response.Header("Location"));
        Assert.Equal(0, target.Requests);
    }

    [Fact]
    public async Task An_image_redirect_is_followed_by_the_host_and_each_hop_is_checked()
    {
        using var target = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "image", "Content-Type: image/png"));
        using var hidden = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, "secret"), IPAddress.IPv6Loopback);
        using var toTarget = new LoopbackHttpServer(_ => $"HTTP/1.1 301 Moved\r\nLocation: http://127.0.0.1:{target.Port}/b.png\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var toHidden = new LoopbackHttpServer(_ => $"HTTP/1.1 302 Found\r\nLocation: http://[::1]:{hidden.Port}/b.png\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Images, LoopbackOnly());

        RemoteFetchResponse followed = await proxy.FetchAsync(Get($"http://127.0.0.1:{toTarget.Port}/a.png"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, followed.Outcome);
        Assert.Equal("image", Encoding.UTF8.GetString(followed.Body!));

        RemoteFetchResponse refused = await proxy.FetchAsync(Get($"http://127.0.0.1:{toHidden.Port}/a.png"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Refused, refused.Outcome);
        Assert.Equal(1, toHidden.Requests);
        Assert.Equal(0, hidden.Requests);
    }

    [Fact]
    public async Task Answers_above_the_cap_fail_whether_announced_or_streamed()
    {
        using var announced = new LoopbackHttpServer(_ => "HTTP/1.1 200 OK\r\nContent-Length: 1000\r\nConnection: close\r\n\r\n" + new string('a', 1000));
        using var streamed = new LoopbackHttpServer(_ => "HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n" + new string('b', 1000));
        using var fits = new LoopbackHttpServer(_ => LoopbackHttpServer.Response(200, new string('c', 100)));
        var options = RemoteProxyOptions.Images with { MaxResponseBytes = 500 };
        using var proxy = new RemoteResourceProxy(options, LoopbackOnly());

        Assert.Equal(RemoteFetchOutcome.TooLarge, (await proxy.FetchAsync(Get($"http://127.0.0.1:{announced.Port}/a"), TestContext.Current.CancellationToken)).Outcome);
        RemoteFetchResponse big = await proxy.FetchAsync(Get($"http://127.0.0.1:{streamed.Port}/a"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.TooLarge, big.Outcome);
        Assert.Equal(502, big.StatusCode);
        Assert.Equal(100, (await proxy.FetchAsync(Get($"http://127.0.0.1:{fits.Port}/a"), TestContext.Current.CancellationToken)).Body!.Length);
    }

    [Fact]
    public async Task A_slow_server_times_out_as_504()
    {
        using var slow = new LoopbackHttpServer(_ =>
        {
            Thread.Sleep(3000);
            return LoopbackHttpServer.Response(200, "late");
        });
        var options = RemoteProxyOptions.Pages with { Timeout = TimeSpan.FromMilliseconds(500) };
        using var proxy = new RemoteResourceProxy(options, LoopbackOnly());
        RemoteFetchResponse response = await proxy.FetchAsync(Get($"http://127.0.0.1:{slow.Port}/a"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.TimedOut, response.Outcome);
        Assert.Equal(504, response.StatusCode);
        Assert.Equal("connect-src https: http: data: blob:", response.Header("Content-Security-Policy"));
    }

    [Fact]
    public async Task An_answer_that_completes_after_the_deadline_is_a_timeout_even_if_the_timer_never_fired()
    {
        // folio-7v2: on a starved pool the cancel timer can run after the answer is complete; the limit is judged by the clock too.
        var clock = new StalledTimerClock();
        using var server = new LoopbackHttpServer(_ =>
        {
            clock.Advance(TimeSpan.FromSeconds(2));
            return LoopbackHttpServer.Response(200, "late");
        });
        var options = RemoteProxyOptions.Pages with { Timeout = TimeSpan.FromMilliseconds(500) };
        using var proxy = new RemoteResourceProxy(options, LoopbackOnly(), clock);
        RemoteFetchResponse response = await proxy.FetchAsync(Get($"http://127.0.0.1:{server.Port}/a"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.TimedOut, response.Outcome);
        Assert.Equal(504, response.StatusCode);
    }

    [Fact]
    public async Task An_answer_within_the_deadline_is_fetched_on_the_same_stalled_clock()
    {
        var clock = new StalledTimerClock();
        using var server = new LoopbackHttpServer(_ =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(100));
            return LoopbackHttpServer.Response(200, "in time");
        });
        var options = RemoteProxyOptions.Pages with { Timeout = TimeSpan.FromMilliseconds(500) };
        using var proxy = new RemoteResourceProxy(options, LoopbackOnly(), clock);
        RemoteFetchResponse response = await proxy.FetchAsync(Get($"http://127.0.0.1:{server.Port}/a"), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Equal("in time", Encoding.UTF8.GetString(response.Body!));
    }

    [Fact]
    public async Task A_head_request_has_no_body()
    {
        using var server = new LoopbackHttpServer(_ => "HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Pages, LoopbackOnly());
        RemoteFetchResponse response = await proxy.FetchAsync(new RemoteFetchRequest("HEAD", $"http://127.0.0.1:{server.Port}/a", NoHeaders), TestContext.Current.CancellationToken);
        Assert.Equal(RemoteFetchOutcome.Fetched, response.Outcome);
        Assert.Null(response.Body);
        Assert.StartsWith("HEAD /a ", server.Last.Head, StringComparison.Ordinal);
    }

    private static RemoteFetchRequest Get(string url) => new("GET", url, NoHeaders);

    /// <summary>A guard that allows only 127.0.0.1, so loopback test servers stand in for public ones and ::1 for a private one.</summary>
    private static RemoteAddressGuard LoopbackOnly() => new(a => a.Equals(IPAddress.Loopback));

    /// <summary>A manual clock whose timers never fire: a pool too starved to run a timer callback, made exact.</summary>
    private sealed class StalledTimerClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new NeverTimer();

        private sealed class NeverTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static LoopbackHttpServer? TryListen(IPAddress address, int port, Func<string, string> answer)
    {
        try
        {
            return new LoopbackHttpServer(answer, address, port);
        }
        catch (SocketException)
        {
            return null; // the port is taken on ::1 by something else: the refusal is still checked
        }
    }
}
