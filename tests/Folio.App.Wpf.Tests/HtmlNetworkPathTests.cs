using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The network paths of an HTML document that never raise <c>WebResourceRequested</c> (folio-qd3, ADR 0820), with a real
/// WebView2: WebRTC (STUN over UDP, TURN over UDP and TCP), WebTransport (QUIC), <c>&lt;link rel=preconnect&gt;</c> to an
/// address and to a name, WebSocket, <c>navigator.sendBeacon</c>, <c>fetch</c> with <c>keepalive</c> and a speculation-rules
/// prefetch. Each path aims at its own listener on 127.0.0.1 (a TCP listener or a UDP socket). In the user-content environment
/// as Folio creates it, no listener may see a connection or a datagram, with remote content blocked or allowed. The control runs
/// the same document in the same view with the environment's browser arguments left out: there the open paths do reach their
/// listeners, which proves each probe and listener would see traffic. The window is off-screen and never activated (ADR 0114).
/// </summary>
public sealed class HtmlNetworkPathTests : IDisposable
{
    /// <summary>How long the listeners keep listening after the page's probes have settled, for a late connection.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(2);

    private readonly WpfUiThread _ui;
    private readonly TestEnvironment _env = new();
    private readonly TestAppViewModel _app = new();
    private readonly EventLog<HtmlViewActivity> _activity = new();
    private readonly string _docs = Path.Combine(Path.GetTempPath(), "folio-html-network-tests", Guid.NewGuid().ToString("N"));
    private UserContentWebEnvironment? _userContent;

    public HtmlNetworkPathTests(WpfUiThread ui)
    {
        _ui = ui;
        Directory.CreateDirectory(_docs);
    }

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    public void Dispose()
    {
        _app.Dispose();
        _userContent?.Dispose();
        _env.Dispose();
        try
        {
            Directory.Delete(_docs, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the browser process may hold a file for a moment; a leftover under %TEMP% is harmless.
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task No_path_outside_the_request_filter_reaches_a_local_listener(bool remoteAllowed) => _ui.RunAsync(async () =>
    {
        _userContent = new UserContentWebEnvironment(_env.Paths);
        using var listeners = new Listeners();
        Dictionary<string, string> page = await RunProbesAsync(listeners, remoteAllowed);

        var reached = listeners.All.Where(l => l.Hits > 0).Select(l => $"{l.Name} ({l.Hits}: {l.First})").ToList();
        Assert.True(reached.Count == 0, "Reached a local listener: " + string.Join("; ", reached));

        // Where the page can tell, the API itself reports failure too.
        Assert.DoesNotContain("open", page["websocket"], StringComparison.Ordinal);
        Assert.DoesNotContain("ready", page["webtransport"], StringComparison.Ordinal);
        Assert.DoesNotContain("srflx", page["webrtc"], StringComparison.Ordinal);
        Assert.DoesNotContain("relay", page["webrtc"], StringComparison.Ordinal);

        // sendBeacon and keepalive fetch do raise WebResourceRequested: the filter refused them (a loopback literal is never remote).
        foreach (Listener l in new[] { listeners.Beacon, listeners.Keepalive })
        {
            string prefix = $"http://127.0.0.1:{l.Port}/";
            await _activity.WaitForAsync(a => a.Kind == HtmlViewActivityKind.RequestBlocked && a.Uri is { } u && u.StartsWith(prefix, StringComparison.Ordinal),
                EditorHarness.Timeout, l.Name + " to be refused by the request filter");
        }
    });

    [Fact]
    public Task Control_without_the_browser_arguments_the_probes_reach_their_listeners() => _ui.RunAsync(async () =>
    {
        _userContent = new UserContentWebEnvironment(_env.Paths, browserArguments: string.Empty);
        using var listeners = new Listeners();
        await RunProbesAsync(listeners, remoteAllowed: true);

        // The paths that were open before ADR 0820 (the CSP and the request filter alone do not stop them). Any listener that the
        // control reaches proves that the same probe in the hardened environment would have been seen.
        // WebSocket, sendBeacon and keepalive fetch are not here: the CSP and the request filter already stop them.
        Listener[] open =
        [
            listeners.Stun, listeners.TurnUdp, listeners.TurnTcp, listeners.WebTransport, listeners.PreconnectAddress,
            listeners.PreconnectName, listeners.Speculation,
        ];
        var silent = open.Where(l => l.Hits == 0).Select(l => l.Name).ToList();
        Assert.True(silent.Count == 0, "Reached nothing even without the arguments: " + string.Join(", ", silent));
    });

    /// <summary>Opens the probe document in a real HTML view, runs every probe and waits for late traffic. Returns the page's results.</summary>
    private async Task<Dictionary<string, string>> RunProbesAsync(Listeners listeners, bool remoteAllowed)
    {
        FolioSettings settings = FolioSettings.Defaults with { Html = FolioSettings.Defaults.Html with { AllowRemoteContent = remoteAllowed } };
        string path = Path.Combine(_docs, "network-paths.html");
        File.WriteAllText(path, ProbeDocument(listeners), new UTF8Encoding(false));

        await using Shell shell = await StartAsync(settings);
        await shell.Model.OpenDocumentAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = shell.Model.ActiveTab!;
        tab.ViewMode = ViewMode.Rendered;
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        HtmlPreviewView html = editor.HtmlView ?? throw new InvalidOperationException("The HTML tab has no HTML view.");
        using (var timeout = new CancellationTokenSource(EditorHarness.Timeout))
        {
            await html.WaitForLoadAsync(timeout.Token);
        }

        Assert.Equal(remoteAllowed, html.Session.State.RemoteAllowed);
        JsonElement result = await html.InvokeAsync(core => Cdp.EvaluateAsync(core, ProbeScript(listeners)));
        var page = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty p in result.EnumerateObject())
        {
            page[p.Name] = p.Value.ToString();
        }

        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Linger)
        {
            await Task.Delay(100);
        }

        foreach ((string name, string value) in page)
        {
            Output?.WriteLine($"page {name}: {value}");
        }

        foreach (Listener l in listeners.All)
        {
            Output?.WriteLine($"listener {l.Name} {l.Protocol} 127.0.0.1:{l.Port}: {l.Hits} {l.First}");
        }

        foreach (HtmlViewActivity a in _activity.Items)
        {
            Output?.WriteLine($"activity {a.Kind} {a.Uri} {a.Detail}");
        }

        return page;
    }

    /// <summary>The document: preconnect and DNS-prefetch links in markup, so they need no script.</summary>
    private static string ProbeDocument(Listeners l) => $"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>network paths</title>
        <link rel="preconnect" href="http://127.0.0.1:{l.PreconnectAddress.Port}">
        <link rel="preconnect" href="https://127.0.0.1:{l.PreconnectAddress.Port}">
        <link rel="preconnect" href="http://localhost:{l.PreconnectName.Port}">
        <link rel="dns-prefetch" href="//folio-qd3-probe.localhost">
        </head>
        <body><p>Network paths outside the request filter.</p></body>
        </html>
        """;

    /// <summary>Runs every scripted probe at once; each settles within a few seconds and reports what the page saw.</summary>
    private static string ProbeScript(Listeners l) => $$"""
        (async () => {
          const wait = ms => new Promise(r => setTimeout(r, ms));
          const guard = async (f) => { try { return await f(); } catch (e) { return 'threw:' + (e && e.name) + ':' + (e && e.message); } };
          const webrtc = () => guard(async () => {
            const pc = new RTCPeerConnection({ iceServers: [
              { urls: 'stun:127.0.0.1:{{l.Stun.Port}}' },
              { urls: 'turn:127.0.0.1:{{l.TurnUdp.Port}}?transport=udp', username: 'u', credential: 'p' },
              { urls: 'turn:127.0.0.1:{{l.TurnTcp.Port}}?transport=tcp', username: 'u', credential: 'p' } ] });
            const types = [];
            pc.onicecandidate = e => { if (e.candidate) types.push(e.candidate.type + '/' + e.candidate.protocol); };
            pc.createDataChannel('probe');
            await pc.setLocalDescription(await pc.createOffer());
            await Promise.race([
              new Promise(r => { pc.onicegatheringstatechange = () => { if (pc.iceGatheringState === 'complete') r(); }; }),
              wait(5000)]);
            const state = pc.iceGatheringState;
            pc.close();
            return 'gathering ' + state + ': ' + types.join(',');
          });
          const webtransport = () => guard(async () => {
            const t = new WebTransport('https://127.0.0.1:{{l.WebTransport.Port}}/probe');
            const r = await Promise.race([t.ready.then(() => 'ready', e => 'failed:' + e), wait(5000).then(() => 'pending')]);
            try { t.close(); } catch (e) { }
            return r;
          });
          const websocket = () => guard(() => new Promise(r => {
            const ws = new WebSocket('ws://127.0.0.1:{{l.WebSocket.Port}}/probe');
            ws.onopen = () => { r('open'); ws.close(); };
            ws.onerror = () => r('error');
            setTimeout(() => r('pending'), 5000);
          }));
          const beacon = () => guard(async () => 'queued:' + navigator.sendBeacon('http://127.0.0.1:{{l.Beacon.Port}}/beacon', 'probe'));
          const keepalive = () => guard(() => fetch('http://127.0.0.1:{{l.Keepalive.Port}}/keepalive', { method: 'POST', body: 'probe', keepalive: true, mode: 'no-cors' })
            .then(() => 'fetched', e => 'failed:' + e));
          const speculation = () => guard(async () => {
            if (!HTMLScriptElement.supports || !HTMLScriptElement.supports('speculationrules')) return 'unsupported';
            const s = document.createElement('script');
            s.type = 'speculationrules';
            s.textContent = JSON.stringify({ prefetch: [{ source: 'list', urls: ['http://127.0.0.1:{{l.Speculation.Port}}/prefetch'] }] });
            document.head.append(s);
            await wait(1000);
            return 'inserted';
          });
          const results = await Promise.all([webrtc(), webtransport(), websocket(), beacon(), keepalive(), speculation()]);
          return { webrtc: results[0], webtransport: results[1], websocket: results[2], beacon: results[3], keepalive: results[4], speculation: results[5] };
        })()
        """;

    private sealed record Shell(Window Window, WindowViewModel Model, WindowEditorHost Host, EditorHostService Service) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Service.DisposeAsync();
            Window.Close();
        }
    }

    private async Task<Shell> StartAsync(FolioSettings settings)
    {
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings, _app.App.Commands, "en-US");
        var service = new EditorHostService(
            _env.Environment, context, _app.App.Commands, new NoDialogs(), new WpfUiDispatcher(_ui.Dispatcher), NullLoggerFactory.Instance,
            new EditorHostOptions { PrewarmSpare = false }, _userContent);
        service.HtmlActivity += (_, a) => _activity.Add(a);
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio HTML network path test",
            Width = 800,
            Height = 600,
            WindowStyle = WindowStyle.None,
            Content = panel,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        host.AttachPanel(panel);
        return new Shell(window, model, host, service);
    }

    /// <summary>One listener per path, all on 127.0.0.1 with ports the system picks.</summary>
    private sealed class Listeners : IDisposable
    {
        public Listener Stun { get; } = Listener.Udp("webrtc-stun");
        public Listener TurnUdp { get; } = Listener.Udp("webrtc-turn-udp");
        public Listener TurnTcp { get; } = Listener.Tcp("webrtc-turn-tcp");
        public Listener WebTransport { get; } = Listener.Udp("webtransport");
        public Listener PreconnectAddress { get; } = Listener.Tcp("preconnect-address");
        public Listener PreconnectName { get; } = Listener.Tcp("preconnect-name");
        public Listener WebSocket { get; } = Listener.Tcp("websocket");
        public Listener Beacon { get; } = Listener.Tcp("beacon");
        public Listener Keepalive { get; } = Listener.Tcp("keepalive-fetch");
        public Listener Speculation { get; } = Listener.Tcp("speculation-prefetch");

        public IEnumerable<Listener> All => [Stun, TurnUdp, TurnTcp, WebTransport, PreconnectAddress, PreconnectName, WebSocket, Beacon, Keepalive, Speculation];

        public void Dispose()
        {
            foreach (Listener l in All) l.Dispose();
        }
    }

    /// <summary>Counts what arrives: accepted TCP connections or UDP datagrams, and the start of the first one. Answers nothing.</summary>
    private sealed class Listener : IDisposable
    {
        private readonly TcpListener? _tcp;
        private readonly UdpClient? _udp;
        private readonly CancellationTokenSource _stop = new();
        private int _hits;
        private string _first = string.Empty;

        private Listener(string name, TcpListener? tcp, UdpClient? udp)
        {
            Name = name;
            _tcp = tcp;
            _udp = udp;
            _ = Task.Run(tcp is not null ? AcceptLoopAsync : ReceiveLoopAsync);
        }

        public string Name { get; }

        public string Protocol => _tcp is not null ? "tcp" : "udp";

        public int Port => _tcp is not null ? ((IPEndPoint)_tcp.LocalEndpoint).Port : ((IPEndPoint)_udp!.Client.LocalEndPoint!).Port;

        public int Hits => Volatile.Read(ref _hits);

        public string First => Volatile.Read(ref _first);

        public static Listener Tcp(string name)
        {
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            return new Listener(name, tcp, null);
        }

        public static Listener Udp(string name) => new(name, null, new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)));

        public void Dispose()
        {
            _stop.Cancel();
            _tcp?.Stop();
            _udp?.Dispose();
            _stop.Dispose();
        }

        private void Note(ReadOnlySpan<byte> start)
        {
            if (Interlocked.Increment(ref _hits) == 1)
            {
                var text = new StringBuilder();
                foreach (byte b in start[..Math.Min(start.Length, 24)])
                {
                    text.Append(b is >= 0x20 and < 0x7f ? (char)b : '.');
                }

                Volatile.Write(ref _first, $"{start.Length} bytes \"{text}\"");
            }
        }

        private async Task AcceptLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _tcp!.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                // Count the connection at once (a preconnect sends nothing); read what comes for a moment for the log.
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        byte[] buffer = new byte[256];
                        int read = 0;
                        try
                        {
                            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                            wait.CancelAfter(TimeSpan.FromMilliseconds(500));
                            read = await client.GetStream().ReadAsync(buffer, wait.Token);
                        }
                        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
                        {
                        }

                        Note(buffer.AsSpan(0, read));
                    }
                });
            }
        }

        private async Task ReceiveLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult datagram = await _udp!.ReceiveAsync(_stop.Token);
                    Note(datagram.Buffer);
                }
                catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException)
                {
                    // ICMP port unreachable from an earlier send (WSAECONNRESET on Windows): keep listening.
                }
            }
        }
    }
}
