using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Net;
using Folio.ViewModels.Editor;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Real WebView2 (ADR 0407, folio-nbp): with remote content allowed, the Markdown preview's request filter answers a remote
/// image with what the host fetched, so the host, not Chromium, decides where the connection goes. A fake resolver stands in
/// for DNS: <c>allowed.example</c> resolves to the test server on 127.0.0.1 (allowed by the test's address rule, standing in for
/// a public address), <c>rebind.example</c> to ::1 (not allowed, standing in for a private address). Chromium cannot resolve
/// either name itself (<c>.example</c> never resolves), so a loaded image proves the host fetched it.
/// </summary>
public sealed class RemoteContentProxyTests : IDisposable
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static string LoadImage(string url) =>
        $$"""new Promise(r => { const i = new Image(); i.onload = () => r('loaded'); i.onerror = () => r('error'); i.src = {{JsonSerializer.Serialize(url)}}; })""";

    [Fact]
    public Task Remote_images_are_fetched_by_the_host_and_a_name_resolving_to_a_refused_address_never_connects() => _env.Environment.WebThread.InvokeAsync(async () =>
    {
        using var publicServer = new PngServer(IPAddress.Loopback, 0);
        int port = publicServer.Port;
        using PngServer? privateServer = PngServer.TryStart(IPAddress.IPv6Loopback, port);
        var guard = new RemoteAddressGuard(
            a => a.Equals(IPAddress.Loopback),
            (host, _) => host switch
            {
                "allowed.example" => Task.FromResult(new[] { IPAddress.Loopback }),
                "rebind.example" => Task.FromResult(new[] { IPAddress.IPv6Loopback }),
                _ => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound)),
            });
        using var proxy = new RemoteResourceProxy(RemoteProxyOptions.Images, guard);

        CoreWebView2Environment environment = await _env.Environment.GetAsync();
        var control = new WebView2();
        var window = TestWindows.MakeNonActivating(new Window { Width = 400, Height = 300, WindowStyle = WindowStyle.None, Content = control });
        window.Show();
        var activities = new EventLog<WebHostActivity>();
        try
        {
            await control.EnsureCoreWebView2Async(environment);
            CoreWebView2 core = control.CoreWebView2;
            AppPageLockdown.ApplySettings(core.Settings);
            using var requests = new RequestBlocker(core, environment, activities.Add, () => new PreviewContentPolicy(null, null, RemoteAllowed: true), proxy);

            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigateToString("<!doctype html><title>remote</title><p>remote images</p>");
            Assert.True(await loaded.Task.WaitAsync(EditorHarness.Timeout));

            string allowed = $"http://allowed.example:{port}/a.png";
            Assert.Equal("loaded", (await Cdp.EvaluateAsync(core, LoadImage(allowed))).GetString());
            Assert.Contains(activities.Items, a => a.Kind == WebHostActivityKind.RemoteImageAllowed && a.Uri == allowed);
            Assert.Equal(1, publicServer.Requests);

            string rebound = $"http://rebind.example:{port}/b.png";
            Assert.Equal("error", (await Cdp.EvaluateAsync(core, LoadImage(rebound))).GetString());
            WebHostActivity refused = await activities.WaitForAsync(a => a.Kind == WebHostActivityKind.RemoteImageRefused && a.Uri == rebound, EditorHarness.Timeout, "the rebound image to be refused");
            TestContext.Current.TestOutputHelper?.WriteLine($"refused: {refused.Detail}; ::1 server on the same port: {privateServer is not null}");
            Assert.Equal(0, privateServer?.Requests ?? 0);

            string literal = $"http://127.0.0.1:{port}/c.png";
            Assert.Equal("error", (await Cdp.EvaluateAsync(core, LoadImage(literal))).GetString());
            await activities.WaitForAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == literal, EditorHarness.Timeout, "the loopback literal to be blocked by the filter");
            Assert.Equal(1, publicServer.Requests);
        }
        finally
        {
            control.Dispose();
            window.Close();
        }
    });

    /// <summary>Answers every connection with a 1x1 PNG, then closes it.</summary>
    private sealed class PngServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private int _requests;

        public PngServer(IPAddress address, int port)
        {
            _listener = new TcpListener(address, port);
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Requests => Volatile.Read(ref _requests);

        public static PngServer? TryStart(IPAddress address, int port)
        {
            try
            {
                return new PngServer(address, port);
            }
            catch (SocketException)
            {
                return null;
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
            byte[] png = Convert.FromBase64String(Png);
            byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: {png.Length}\r\nConnection: close\r\n\r\n");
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

                using (client)
                {
                    try
                    {
                        NetworkStream stream = client.GetStream();
                        byte[] buffer = new byte[4096];
                        var request = new StringBuilder();
                        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                        {
                            int read = await stream.ReadAsync(buffer);
                            if (read == 0)
                            {
                                break;
                            }

                            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                        }

                        Interlocked.Increment(ref _requests);
                        await stream.WriteAsync(head);
                        await stream.WriteAsync(png);
                    }
                    catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
                    {
                    }
                }
            }
        }
    }
}
