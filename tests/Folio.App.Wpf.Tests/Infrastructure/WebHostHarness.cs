using System.IO;
using System.Text.Json;
using System.Windows;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Paths;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>A temp data directory (FOLIO_DATA_DIR equivalent) and an app environment on it.</summary>
internal sealed class TestEnvironment : IDisposable
{
    public TestEnvironment()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-webhost-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = AppPaths.Resolve(Root, _ => null, _ => throw new InvalidOperationException("known folders must not be used"));
        Environment = new AppWebEnvironment(Paths, LocateWebRoot());
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public AppWebEnvironment Environment { get; }

    /// <summary>The web\ folder of the built app: beside the test assembly if copied, else the app's output.</summary>
    public static string LocateWebRoot()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "web");
        if (File.Exists(Path.Combine(local, AppPagePolicy.EditorPage))) return local;
        throw new InvalidOperationException($"No built web layer at '{local}'. Build Folio.App.Wpf (it copies src/Folio.Web/dist to web\\).");
    }

    public void Dispose()
    {
        Environment.Dispose(); // stops its WebView2 thread (ADR 0135); every WebView is closed by now

        // The browser process may still hold files for a moment after the last WebView closed;
        // the folder is under %TEMP% and holds only regenerable cache, so a leftover is harmless.
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>An event and the <see cref="System.Diagnostics.Stopwatch"/> timestamp at which it was raised.</summary>
internal sealed record Stamped<T>(T Value, long At);

internal static class Stamped
{
    public static Stamped<T> Now<T>(T value) => new(value, System.Diagnostics.Stopwatch.GetTimestamp());
}

/// <summary>An <see cref="EditorWebView"/> in an off-screen window, with its events recorded.</summary>
internal sealed class EditorHarness : IAsyncDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private EditorHarness(Window window, EditorWebView editor)
    {
        Window = window;
        Editor = editor;
    }

    public Window Window { get; }

    public EditorWebView Editor { get; }

    /// <summary>Stands in for Core: the text <c>doc.open</c> sends after every handshake.</summary>
    public string DocumentText { get; set; } = "";

    public long DocumentVersion { get; set; } = 1;

    public string DocId { get; } = "doc-" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>Synchronous time of showing the test window (WPF window + layout of the empty WebView2 host).</summary>
    public TimeSpan WindowShowTime { get; private set; }

    /// <summary>Time until InitializeAsync completed (control created, lockdown applied, navigation started).</summary>
    public TimeSpan InitializeTime { get; private set; }

    public EventLog<WebHostActivity> Activities { get; } = new();

    public EventLog<DocumentOpenedInfo> Opened { get; } = new();

    public EventLog<Exception> OpenFailures { get; } = new();

    public EventLog<BridgeDiagnostic> Diagnostics { get; } = new();

    /// <summary>Completed <c>bridge.hello</c> handshakes (one per page load), with the <see cref="System.Diagnostics.Stopwatch"/> time they arrived.</summary>
    public EventLog<Stamped<HelloPayload>> Handshakes { get; } = new();

    /// <summary><c>view.ready</c> events: render-complete for a <c>doc.open</c> (ADR 0124), with their arrival time.</summary>
    public EventLog<Stamped<ViewReadyPayload>> Rendered { get; } = new();

    /// <summary><see cref="EditorWebView.DocumentOpened"/> events with their arrival time.</summary>
    public EventLog<Stamped<DocumentOpenedInfo>> OpenedAt { get; } = new();

    public static HelloResult HelloResult { get; } = ReadHelloResult();

    /// <summary>Creates the window and editor and starts initialization. Call on the UI thread.</summary>
    /// <param name="beforeInitialize">Runs after the window is shown and before <see cref="EditorWebView.InitializeAsync"/>.</param>
    public static async Task<EditorHarness> StartAsync(
        AppWebEnvironment environment,
        string text,
        Func<EditorWebViewOptions, EditorWebViewOptions>? configure = null,
        Action? afterWindowShown = null,
        Action<EditorHarness>? beforeInitialize = null,
        string languageId = "markdown",
        string displayName = "test.md")
    {
        EditorHarness? harness = null;
        var options = new EditorWebViewOptions
        {
            BuildId = "dev",
            Hello = (_, _) => ValueTask.FromResult(HelloResult),
            OpenDocument = _ => ValueTask.FromResult(harness!.CreateOpenPayload()),
            BridgeDiagnostics = d => harness?.Diagnostics.Add(d),
        };
        if (configure is not null) options = configure(options);

        var editor = new EditorWebView(environment, options);
        var window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio WebHost test",
            Width = 900,
            Height = 700,
            WindowStyle = WindowStyle.None,
            Content = editor,
        });
        harness = new EditorHarness(window, editor) { DocumentText = text, LanguageId = languageId, DisplayName = displayName };
        editor.Activity += (_, a) => harness.Activities.Add(a);
        editor.DocumentOpened += (_, o) => harness.Opened.Add(o);
        editor.DocumentOpenFailed += (_, e) => harness.OpenFailures.Add(e);
        editor.DocumentOpened += (_, o) => harness.OpenedAt.Add(Stamped.Now(o));
        editor.Endpoint.HandshakeCompleted += (_, hello) => harness.Handshakes.Add(Stamped.Now(hello));
        editor.Endpoint.OnEvent(BridgeMessages.ViewReady, ready => harness.Rendered.Add(Stamped.Now(ready)));
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        window.Show();
        harness.WindowShowTime = System.Diagnostics.Stopwatch.GetElapsedTime(t0);
        afterWindowShown?.Invoke();
        beforeInitialize?.Invoke(harness);
        t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        await editor.InitializeAsync();
        harness.InitializeTime = System.Diagnostics.Stopwatch.GetElapsedTime(t0);
        return harness;
    }

    /// <summary>The language id and name the harness opens its document with (Markdown unless a test says otherwise).</summary>
    public string LanguageId { get; init; } = "markdown";

    public string DisplayName { get; init; } = "test.md";

    public DocOpenPayload CreateOpenPayload() => new()
    {
        DocId = DocId,
        DisplayName = DisplayName,
        LanguageId = LanguageId,
        NewLineEol = EolKind.Crlf,
        Content = DocumentText,
        Version = DocumentVersion,
        ReadOnly = false,
    };

    public Task<DocumentOpenedInfo> WaitForOpenAsync(int generation, TimeSpan? timeout = null) =>
        Opened.WaitForAsync(o => o.Generation == generation, timeout ?? Timeout, $"doc.open of generation {generation}");

    public Task<WebHostActivity> WaitForActivityAsync(Func<WebHostActivity, bool> match, string what, TimeSpan? timeout = null) =>
        Activities.WaitForAsync(match, timeout ?? Timeout, what);

    /// <summary>Reads the page's text back through the bridge (page-to-host, chunked when large).</summary>
    public Task<DocGetTextResult> GetPageTextAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Editor.Endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = DocId }, cancellationToken), cancellationToken);

    /// <summary>Evaluates script in the page, awaiting a returned promise (DevTools Runtime.evaluate).</summary>
    public Task<JsonElement> EvaluateAsync(string expression) => Cdp.EvaluateAsync(Editor, expression);

    public async ValueTask DisposeAsync()
    {
        await Editor.DisposeAsync();
        Window.Close();
    }

    private static HelloResult ReadHelloResult()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "bridge-contract", "bridge.hello.response.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("payload").Deserialize(BridgeJsonContext.Default.HelloResult)!;
    }
}
