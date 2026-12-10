using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Folio.Core.Net;
using Xunit;

namespace Folio.Core.Tests.Net;

/// <summary>
/// The shared remote-address rule (ADR 0407; folio-nbp, folio-7kw.11, folio-s47): the address table, the URL and host checks
/// that run without the network (every spelling of a local address the URL parser accepts), and the guard that resolves a
/// name itself, bounded by a timeout, keeps only allowed addresses and refuses when nothing is left.
/// </summary>
public sealed class RemoteAddressPolicyTests
{
    [Theory]
    // IPv4: this network, private, CGNAT, loopback, link-local, IETF, documentation, 6to4 relay, benchmarking, multicast, reserved.
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("10.0.0.1")]
    [InlineData("10.255.255.255")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.254")]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.0.9")]
    [InlineData("169.254.169.254")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.8")]
    [InlineData("192.0.2.1")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.1.1")]
    [InlineData("198.18.0.1")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.7")]
    [InlineData("203.0.113.9")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.250")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    // IPv6: unspecified, loopback, IPv4-compatible, IPv4-mapped forms of local addresses, NAT64 of local, local-use NAT64,
    // discard, link-local, site-local, unique-local, multicast, Teredo, ORCHID, documentation, 6to4 of local, unassigned.
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::127.0.0.1")]
    [InlineData("::8.8.8.8")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:7f00:1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:192.168.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("64:ff9b::127.0.0.1")]
    [InlineData("64:ff9b:1::8.8.8.8")]
    [InlineData("100::1")]
    [InlineData("fe80::1")]
    [InlineData("fe80::1%5")]
    [InlineData("febf::1")]
    [InlineData("fec0::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::1")]
    [InlineData("2001::1")]
    [InlineData("2001:10::1")]
    [InlineData("2001:db8::1")]
    [InlineData("3fff::1")]
    [InlineData("2002:7f00:1::1")]
    [InlineData("2002:c0a8:101::1")]
    [InlineData("2002:a00:1::")]
    [InlineData("4000::1")]
    [InlineData("1::1")]
    public void Local_private_and_reserved_addresses_are_not_public(string address)
    {
        Assert.False(RemoteAddressPolicy.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("93.184.215.14")]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("172.32.0.1")]
    [InlineData("100.128.0.1")]
    [InlineData("192.0.3.1")]
    [InlineData("11.0.0.1")]
    [InlineData("223.255.255.254")]
    [InlineData("2606:4700::1111")]
    [InlineData("2a00:1450:4001:80b::200e")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9b::808:808")]
    [InlineData("2002:808:808::1")]
    public void Public_addresses_are_public(string address)
    {
        Assert.True(RemoteAddressPolicy.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    // Literal addresses in every spelling the URL parser (and Chromium's) reads: decimal, hex, octal, short forms, trailing dot,
    // full-width digits, bracketed IPv6 with mapped, compatible, NAT64, 6to4 and zone forms.
    [InlineData("http://127.0.0.1/x.png")]
    [InlineData("http://127.0.0.1:8080/x.png")]
    [InlineData("http://0x7f.1/x.png")]
    [InlineData("http://0x7f000001/x.png")]
    [InlineData("http://2130706433/x.png")]
    [InlineData("http://017700000001/x.png")]
    [InlineData("http://127.1/x.png")]
    [InlineData("http://0177.0.0.1/x.png")]
    [InlineData("http://127.0.0.0x1/x.png")]
    [InlineData("http://127.0.0.1./x.png")]
    [InlineData("http://0x7f.0x0.0x0.0x1/x.png")]
    [InlineData("http://\uff11\uff12\uff17.\uff10.\uff10.\uff11/x.png")]
    [InlineData("http://0/x.png")]
    [InlineData("http://10.1.2.3/x.png")]
    [InlineData("http://192.168.0.1/x.png")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://100.64.0.1/x.png")]
    [InlineData("http://[::1]/x.png")]
    [InlineData("http://[0:0:0:0:0:0:0:1]/x.png")]
    [InlineData("http://[::]/x.png")]
    [InlineData("http://[::ffff:127.0.0.1]/x.png")]
    [InlineData("http://[::ffff:7f00:1]/x.png")]
    [InlineData("http://[::ffff:a00:1]/x.png")]
    [InlineData("http://[::127.0.0.1]/x.png")]
    [InlineData("http://[64:ff9b::7f00:1]/x.png")]
    [InlineData("http://[2002:7f00:1::]/x.png")]
    [InlineData("http://[fe80::1%25eth0]/x.png")]
    [InlineData("http://[fd00::1]/x.png")]
    // Names that are local by definition, Folio's own hosts and single-label names.
    [InlineData("http://localhost/x.png")]
    [InlineData("http://LOCALHOST/x.png")]
    [InlineData("http://localhost./x.png")]
    [InlineData("http://LocalHost.:8080/x.png")]
    [InlineData("http://\uff4c\uff4f\uff43\uff41\uff4c\uff48\uff4f\uff53\uff54/x.png")]
    [InlineData("http://app.localhost/x.png")]
    [InlineData("http://printer.local/x.png")]
    [InlineData("http://printer.local./x.png")]
    [InlineData("http://nas.home.arpa/x.png")]
    [InlineData("http://corp.internal/x.png")]
    [InlineData("http://router/x.png")]
    [InlineData("http://router./x.png")]
    [InlineData("https://app.folio.invalid/editor.html")]
    [InlineData("https://doc-0123456789abcdef.folio.invalid/x.png")]
    [InlineData("https://0123456789abcdef.folio-user.invalid/x.png")]
    // Not plain http(s).
    [InlineData("https://user@example.com/x.png")]
    [InlineData("https://user:pw@example.com/x.png")]
    [InlineData("ftp://example.com/x.png")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("wss://example.com/socket")]
    public void Local_addresses_and_names_are_refused_without_the_network(string url)
    {
        Assert.NotNull(RemoteAddressPolicy.CheckUrl(new Uri(url)));
    }

    [Theory]
    [InlineData("https://example.com/x.png", "example.com")]
    [InlineData("http://EXAMPLE.com./x.png", "example.com")]
    [InlineData("https://8.8.8.8/x.png", "8.8.8.8")]
    [InlineData("https://[2606:4700::1111]/x.png", "2606:4700::1111")]
    [InlineData("https://b\u00fccher.example/x.png", "xn--bcher-kva.example")]
    // A look-alike of localhost (Cyrillic o) is just another name: punycode, resolved and judged by its addresses.
    [InlineData("https://l\u043ecalhost.example/x.png", "xn--lcalhost-nbh.example")]
    public void Public_urls_pass_and_the_host_is_the_resolvable_form(string url, string host)
    {
        var uri = new Uri(url);
        Assert.Null(RemoteAddressPolicy.CheckUrl(uri));
        Assert.Equal(host, RemoteAddressPolicy.HostOf(uri));
    }

    [Fact]
    public async Task A_public_name_that_resolves_to_a_private_address_is_refused()
    {
        var guard = new RemoteAddressGuard(resolve: Resolver(("rebind.example", ["10.0.0.5"])));
        RemoteAddressRefusedException e = await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("rebind.example", TestContext.Current.CancellationToken));
        Assert.Contains("not a public address", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:192.168.1.10")]
    [InlineData("169.254.169.254")]
    [InlineData("fd00::5")]
    [InlineData("64:ff9b::a00:1")]
    public async Task Every_local_answer_of_the_resolver_is_refused(string answer)
    {
        var guard = new RemoteAddressGuard(resolve: Resolver(("evil.example", [answer])));
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("evil.example", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Only_the_public_addresses_of_a_mixed_answer_are_kept()
    {
        var guard = new RemoteAddressGuard(resolve: Resolver(("mixed.example", ["127.0.0.1", "93.184.215.14", "::ffff:10.0.0.1", "::ffff:8.8.8.8", "2606:4700::1111"])));
        IPAddress[] allowed = await guard.ResolveAllowedAsync("mixed.example", TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "93.184.215.14", "8.8.8.8", "2606:4700::1111" }, allowed.Select(a => a.ToString()));
    }

    [Fact]
    public async Task This_machines_own_addresses_are_refused_even_when_public()
    {
        IPAddress own = IPAddress.Parse("93.184.215.14");
        var guard = new RemoteAddressGuard(RemoteAddressGuard.PublicAndNotOwn(() => [own]), Resolver(("me.example", ["93.184.215.14"])));
        Assert.False(guard.IsAllowedAddress(own));
        Assert.False(guard.IsAllowedAddress(IPAddress.Parse("::ffff:93.184.215.14")));
        Assert.True(guard.IsAllowedAddress(IPAddress.Parse("8.8.8.8")));
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("me.example", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("93.184.215.14", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_default_rule_knows_this_machines_addresses()
    {
        IReadOnlyCollection<IPAddress> own = MachineAddresses.Current();
        Assert.Contains(own, a => IPAddress.IsLoopback(a));
        var guard = new RemoteAddressGuard();
        Assert.All(own, a => Assert.False(guard.IsAllowedAddress(a), $"{a} is this machine's own address"));
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("printer.local")]
    [InlineData("router")]
    [InlineData("app.folio.invalid")]
    [InlineData("127.0.0.1")]
    [InlineData("0x7f.1")]
    [InlineData("2130706433")]
    [InlineData("[::1]")]
    public async Task Refused_names_and_literals_never_reach_the_resolver(string host)
    {
        int calls = 0;
        var guard = new RemoteAddressGuard(resolve: (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new[] { IPAddress.Parse("93.184.215.14") });
        });
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync(host, TestContext.Current.CancellationToken));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task A_public_literal_is_used_as_is_without_resolving()
    {
        var guard = new RemoteAddressGuard(resolve: (_, _) => throw new InvalidOperationException("must not resolve"));
        IPAddress[] allowed = await guard.ResolveAllowedAsync("8.8.8.8", TestContext.Current.CancellationToken);
        Assert.Equal(new[] { IPAddress.Parse("8.8.8.8") }, allowed);
    }

    [Fact]
    public async Task A_failure_to_resolve_blocks()
    {
        var failing = new RemoteAddressGuard(resolve: (_, _) => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound)));
        RemoteAddressRefusedException e = await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => failing.ResolveAllowedAsync("nowhere.example", TestContext.Current.CancellationToken));
        Assert.Contains("could not be resolved", e.Message, StringComparison.Ordinal);

        var empty = new RemoteAddressGuard(resolve: (_, _) => Task.FromResult(Array.Empty<IPAddress>()));
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => empty.ResolveAllowedAsync("empty.example", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_resolver_that_never_answers_is_cut_off_by_the_timeout()
    {
        // The fake ignores its cancellation token, as a stuck system resolver might: the guard still gives up on time.
        var never = new TaskCompletionSource<IPAddress[]>();
        var guard = new RemoteAddressGuard(resolve: (_, _) => never.Task, resolveTimeout: TimeSpan.FromMilliseconds(200));
        var clock = Stopwatch.StartNew();
        RemoteAddressRefusedException e = await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("slow.example", TestContext.Current.CancellationToken));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"took {clock.Elapsed}");
        Assert.Contains("did not resolve within", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_callers_cancellation_is_not_turned_into_a_refusal()
    {
        var never = new TaskCompletionSource<IPAddress[]>();
        var guard = new RemoteAddressGuard(resolve: (_, _) => never.Task);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.ResolveAllowedAsync("slow.example", cancel.Token));
    }

    [Fact]
    public async Task The_real_resolver_refuses_localhost_names_and_reserved_names_that_do_not_resolve()
    {
        // No network traffic leaves the machine: .invalid never resolves (RFC 6761) and localhost is refused by name.
        var guard = new RemoteAddressGuard();
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("localhost", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<RemoteAddressRefusedException>(() => guard.ResolveAllowedAsync("folio-nothing.invalid", TestContext.Current.CancellationToken));
    }

    internal static Func<string, CancellationToken, Task<IPAddress[]>> Resolver(params (string Host, string[] Addresses)[] table) =>
        (host, _) =>
        {
            foreach ((string name, string[] addresses) in table)
            {
                if (string.Equals(name, host, StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());
                }
            }

            return Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound));
        };
}
