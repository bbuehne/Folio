using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Latex;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Search;
using Microsoft.Extensions.Logging.Abstractions;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The LaTeX PDF view with a real WebView2 and real PDFs compiled by the pinned Tectonic (folio-7kw.4, ADR 0203). The compile itself
/// is faked (a build service that hands out those PDFs; Core's real-compile tests cover Tectonic): what is tested here is the
/// hosting: pdf.js in the user-content environment on its own origin with no bridge, the narrow message channel, what the request
/// filter serves, the reading position across rebuilds, find, the bars and the error panel. Off-screen, never activated (ADR 0114).
/// </summary>
public sealed class PdfViewTests : IDisposable
{
    private static readonly TimeSpan Timeout = EditorHarness.Timeout;
    private readonly WpfUiThread _ui;
    private readonly TestEnvironment _env = new();
    private readonly TestAppViewModel _app = new();
    private readonly UserContentWebEnvironment _userContent;
    private readonly EventLog<PdfViewActivity> _activity = new();
    private readonly FakeTectonic _tectonic = new();
    private readonly FakeBuilds _builds = new();
    private readonly RecordingLauncher _launcher = new();
    private readonly AgreeingPrompt _prompt = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-pdf-view-tests", Guid.NewGuid().ToString("N"));
    private readonly string _docs;
    private LatexEngineViewModel? _engine;

    public PdfViewTests(WpfUiThread ui)
    {
        _ui = ui;
        _userContent = new UserContentWebEnvironment(_env.Paths);
        _docs = Path.Combine(_root, "docs");
        Directory.CreateDirectory(_docs);
    }

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    public void Dispose()
    {
        _engine?.Dispose();
        _app.Dispose();
        _userContent.Dispose();
        _env.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover under %TEMP% is harmless.
        }
    }

    // ---- Shell ------------------------------------------------------------------------------------------------------------------

    private sealed record Shell(Window Window, WindowViewModel Model, WindowEditorHost Host, EditorHostService Service, EditorHostPanel Panel) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Service.DisposeAsync();
            Window.Close();
        }
    }

    private async Task<Shell> StartAsync()
    {
        var dispatcher = new WpfUiDispatcher(_ui.Dispatcher);
        _engine = new LatexEngineViewModel(_tectonic, dispatcher, NullLogger.Instance);
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _app.App.Commands, "en-US")
        {
            LinkOpener = _app.App,
            ExternalLauncher = _launcher,
            LinkConsent = new ExternalLinkConsent(_prompt, _ => true),
            Latex = new LatexServices(_engine, _builds),
        };
        var service = new EditorHostService(
            _env.Environment, context, _app.App.Commands, new NoDialogs(), dispatcher, NullLoggerFactory.Instance,
            new EditorHostOptions { PrewarmSpare = false }, _userContent);
        service.PdfActivity += (_, a) => _activity.Add(a);
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio PDF view test",
            Width = 1000,
            Height = 760,
            WindowStyle = WindowStyle.None,
            Content = panel,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        host.AttachPanel(panel);
        return new Shell(window, model, host, service, panel);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }

    /// <summary>A PDF compiled by the pinned Tectonic (src/Folio.Web/tests/e2e/assets/pdf, tools/latex/Build-PdfViewAssets.ps1).</summary>
    private static string Asset(string name) => Path.Combine(RepoRoot(), "src", "Folio.Web", "tests", "e2e", "assets", "pdf", name);

    private string WriteTex(string name = "paper.tex", string text = "\\documentclass{article}\n\\begin{document}\nHi\n\\end{document}\n")
    {
        string path = Path.Combine(_docs, name);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<(DocumentTabViewModel Tab, TabEditor Editor, PdfPreviewView Pdf)> OpenAsync(Shell shell, string path, ViewMode mode = ViewMode.Rendered)
    {
        await shell.Model.OpenDocumentAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = shell.Model.ActiveTab!;
        tab.ViewMode = mode;
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        PdfPreviewView pdf = editor.PdfView ?? throw new InvalidOperationException("The LaTeX tab has no PDF view.");
        await UntilAsync(() => pdf.IsPageReady, "the PDF page to be ready");
        return (tab, editor, pdf);
    }

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (!condition())
        {
            if (Stopwatch.GetElapsedTime(t0) > Timeout) throw new TimeoutException("Timed out waiting for " + what);
            await Task.Delay(25);
        }
    }

    private static async Task WaitPdfAsync(PdfPreviewView pdf)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        await pdf.WaitForPdfAsync(timeout.Token);
    }

    private static Task<JsonElement> EvalAsync(PdfPreviewView pdf, string expression) =>
        pdf.InvokeAsync(core => Cdp.EvaluateAsync(core, expression));

    private static async Task<string?> EvalStringAsync(PdfPreviewView pdf, string expression)
    {
        JsonElement value = await EvalAsync(pdf, expression);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ValueKind == JsonValueKind.Undefined ? null : value.ToString();
    }

    private static async Task UntilPageAsync(PdfPreviewView pdf, string condition, string what)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            if ((await EvalAsync(pdf, $"Boolean({condition})")).ValueKind == JsonValueKind.True) return;
            await Task.Delay(50);
        }

        throw new TimeoutException("Timed out waiting for " + what);
    }

    /// <summary>The page at the top of the shown viewer.</summary>
    private const string TopPage =
        "(() => { const s = document.querySelector('.folio-pdf-slot:not(.folio-pdf-slot-pending)'); if (!s) return 0; " +
        "const p = [...s.querySelectorAll('.page[data-page-number]')].find(p => s.scrollTop < p.offsetTop + p.offsetHeight); " +
        "return p ? Number(p.dataset.pageNumber) : 0; })()";

    // ---- Hosting and isolation ----------------------------------------------------------------------------------------------------

    [Fact]
    public Task Pdfjs_shows_the_compiled_pdf_on_its_own_origin_with_no_bridge() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = true;
        _builds.Pdf = Asset("pages.pdf");
        await using Shell shell = await StartAsync();
        (_, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());
        await WaitPdfAsync(pdf);

        Assert.Equal(1, pdf.OpenedRevision);
        Assert.Equal(PdfViewHosting.PageUrl, await pdf.InvokeAsync(core => Task.FromResult(core.Source)));
        await UntilPageAsync(pdf, "document.querySelectorAll('.folio-pdf-slot .page canvas').length > 0", "a page to be drawn");
        await UntilPageAsync(pdf, "document.querySelector('.textLayer') && document.querySelector('.textLayer').textContent.includes('Alpha page one')", "the text layer");

        // No bridge: web messages are the only channel; no host objects; no dev tools; no browser keys.
        Assert.True(await pdf.InvokeAsync(core => Task.FromResult(core.Settings.IsWebMessageEnabled)));
        Assert.False(await pdf.InvokeAsync(core => Task.FromResult(core.Settings.AreHostObjectsAllowed)));
        Assert.False(await pdf.InvokeAsync(core => Task.FromResult(core.Settings.AreDevToolsEnabled)));
        Assert.False(await pdf.InvokeAsync(core => Task.FromResult(core.Settings.AreBrowserAcceleratorKeysEnabled)));
        string? hostObject = await EvalStringAsync(pdf,
            "(() => { try { const o = window.chrome.webview.hostObjects.sync.folio; return o === undefined || o === null ? 'none' : 'object:' + typeof o; } catch (e) { return 'error'; } })()");
        Assert.DoesNotContain("object:", hostObject ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal("false", await EvalStringAsync(pdf, "String('monaco' in window || '__folioBridge' in window || document.getElementById('folio-editor') !== null)"));

        // The app pages' origin and anything else are out of reach; only the page's folder and the PDF were served.
        Assert.Equal("blocked", await EvalStringAsync(pdf,
            "fetch('https://app.folio.invalid/editor.html').then(r => 'status ' + r.status, () => 'blocked')"));
        Assert.Equal("status 403", await EvalStringAsync(pdf,
            "fetch('/licenses/pdfjs-dist/LICENSE.txt').then(r => 'status ' + r.status, () => 'blocked')"));
        Assert.Equal("status 404", await EvalStringAsync(pdf,
            "fetch('/document/99.pdf').then(r => 'status ' + r.status, () => 'blocked')"));
        Assert.DoesNotContain(_activity.Items, a => a.Kind == PdfViewActivityKind.Served && a.Uri?.Contains("app.folio.invalid", StringComparison.Ordinal) == true);
        Assert.Contains(_activity.Items, a => a.Kind == PdfViewActivityKind.Served && a.Uri == "https://pdf.folio.invalid/document/1.pdf");
    });

    [Fact]
    public Task Messages_that_are_not_protocol_v1_are_refused_and_change_nothing() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = true;
        _builds.Pdf = Asset("pages.pdf");
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());
        await WaitPdfAsync(pdf);
        double zoom = tab.EffectiveZoom;

        await EvalAsync(pdf, "window.chrome.webview.postMessage({ v: 1, type: 'navigate', url: 'https://example.com' })");
        await EvalAsync(pdf, "window.chrome.webview.postMessage({ v: 1, type: 'zoomRequest', zoom: 400 })");
        await EvalAsync(pdf, "window.chrome.webview.postMessage('{\"v\":1,\"id\":\"1\",\"kind\":\"request\",\"type\":\"bridge.hello\"}')");
        await _activity.WaitForAsync(a => a.Kind == PdfViewActivityKind.MessageRefused, Timeout, "a refused message");
        await UntilAsync(() => _activity.Items.Count(a => a.Kind == PdfViewActivityKind.MessageRefused) >= 3, "three refusals");
        Assert.Equal(zoom, tab.EffectiveZoom);

        // A valid wish does reach the tab.
        await EvalAsync(pdf, "window.chrome.webview.postMessage({ v: 1, type: 'zoomRequest', zoom: 1.5 })");
        await UntilAsync(() => Math.Abs(tab.EffectiveZoom - 1.5) < 0.01, "the zoom request to reach the tab");
    });

    /// <summary>One page that is all one link to <paramref name="url"/>.</summary>
    private string WriteLinkPdf(string url)
    {
        string[] objects =
        [
            "<</Type /Catalog /Pages 2 0 R>>",
            "<</Type /Pages /Kids [3 0 R] /Count 1>>",
            "<</Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Annots [4 0 R]>>",
            $"<</Type /Annot /Subtype /Link /Rect [0 0 400 400] /Border [0 0 0] /A <</S /URI /URI ({url})>>>>",
        ];
        var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int xref = pdf.Length;
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<</Size {objects.Length + 1} /Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
        string path = Path.Combine(_root, "link.pdf");
        File.WriteAllBytes(path, System.Text.Encoding.Latin1.GetBytes(pdf.ToString()));
        return path;
    }

    [Fact]
    public Task A_click_on_a_web_link_in_the_pdf_asks_and_then_opens_the_browser() => _ui.RunAsync(async () =>
    {
        const string Url = "https://example.com/paper?id=1";
        _tectonic.Installed = true;
        _builds.Pdf = WriteLinkPdf(Url);
        await using Shell shell = await StartAsync();
        (_, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());
        await WaitPdfAsync(pdf);
        await UntilPageAsync(pdf, "document.querySelector('.annotationLayer a[href]')", "the link to be drawn");
        string at = await EvalStringAsync(pdf, "(() => { const r = document.querySelector('.annotationLayer a[href]').getBoundingClientRect(); "
            + "return JSON.stringify({ x: r.left + r.width / 2, y: r.top + Math.min(40, r.height / 2) }); })()") ?? "{}";
        using JsonDocument point = JsonDocument.Parse(at);
        double x = point.RootElement.GetProperty("x").GetDouble();
        double y = point.RootElement.GetProperty("y").GetDouble();

        // As HtmlPreviewTests does: the window is never activated, so emulate focus for the page; move before pressing.
        await pdf.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", "{\"enabled\":true}"));
        string move = JsonSerializer.Serialize(new { type = "mouseMoved", x, y });
        await pdf.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", move));
        foreach (string type in new[] { "mousePressed", "mouseReleased" })
        {
            string parameters = JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 });
            await pdf.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", parameters));
        }

        PdfViewActivity followed = await _activity.WaitForAsync(a => a.Kind == PdfViewActivityKind.LinkFollowed, Timeout, "the link to be followed");
        Assert.Equal("opened", followed.Detail);
        Assert.Equal(Url, Assert.Single(_prompt.Asked).Address);
        Assert.Equal(Url, Assert.Single(_launcher.Opened).AbsoluteUri);
        Assert.Equal(PdfViewHosting.PageUrl, await pdf.InvokeAsync(core => Task.FromResult(core.Source)));
    });

    // ---- Rebuilds -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public Task A_rebuild_keeps_the_reading_position_and_a_failed_one_keeps_the_pdf() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = true;
        _builds.Pdf = Asset("pages.pdf");
        await using Shell shell = await StartAsync();
        (_, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());
        await WaitPdfAsync(pdf);
        LatexPreviewSession session = pdf.Session;

        await EvalAsync(pdf, "(() => { const s = document.querySelector('.folio-pdf-slot'); const p = s.querySelector('.page[data-page-number=\"4\"]'); s.scrollTop = p.offsetTop + p.offsetHeight / 2; return 1; })()");
        Output?.WriteLine("after scroll: " + await EvalStringAsync(pdf, "(() => { const s = document.querySelector('.folio-pdf-slot'); return JSON.stringify({ top: s.scrollTop, h: s.clientHeight, sh: s.scrollHeight, pages: s.querySelectorAll('.page').length }); })()"));
        try
        {
            await UntilAsync(() => session.LastPosition?.Page == 4, "the position to reach the session");
        }
        finally
        {
            foreach (PdfViewActivity a in _activity.Items) Output?.WriteLine($"{a.Kind} {a.Uri} {a.Detail}");
            Output?.WriteLine("position: " + session.LastPosition);
        }

        _builds.Last!.CompleteWith(_builds.Pdf); // an agent's edit rebuilt it
        await UntilAsync(() => session.PdfState.Revision == 2, "the second revision");
        await WaitPdfAsync(pdf);
        Assert.Equal(2, pdf.OpenedRevision);
        Assert.Equal("4", await EvalStringAsync(pdf, TopPage));
        Assert.Equal("1", await EvalStringAsync(pdf, "document.querySelectorAll('.folio-pdf-slot').length"));

        _builds.Last.Fail(new LatexDiagnostic(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, "paper.tex", Path.Combine(_docs, "paper.tex"), 3, "Undefined control sequence"));
        await UntilAsync(() => session.IsStale, "the stale mark");
        Assert.Equal(2, session.PdfState.Revision);
        Assert.Equal("4", await EvalStringAsync(pdf, TopPage)); // still showing the last good PDF where the reader was
    });

    [Fact]
    public Task Find_searches_the_pdf_through_the_shared_find_bar() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = true;
        _builds.Pdf = Asset("pages.pdf");
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());
        await WaitPdfAsync(pdf);

        FindRequest? request = tab.RunFind(FindAction.Find, "Needle");

        Assert.Equal(FindPane.Preview, request?.Pane);
        Assert.True(pdf.Session.Find.IsOpen);
        await UntilAsync(() => pdf.Session.Find.StatusText == "1 of 3", "the match count");
        tab.RunFind(FindAction.FindNext);
        await UntilAsync(() => pdf.Session.Find.StatusText == "2 of 3", "the next match");
        Assert.Equal("PdfFindInput", AutomationProperties.GetAutomationId(pdf.FindInput!));
    });

    // ---- Bars and the error panel ------------------------------------------------------------------------------------------------

    [Fact]
    public Task The_consent_bar_asks_first_and_not_now_leaves_the_tab_in_raw() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = false;
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, PdfPreviewView pdf) = await OpenAsync(shell, WriteTex());

        LatexBuildBar bar = Descendants(pdf).OfType<LatexBuildBar>().Single();
        Border consent = Named<Border>(bar, "LatexConsentBar");
        Assert.Equal(Visibility.Visible, consent.Visibility);
        Assert.Equal("LaTeX needs the Tectonic engine (21 MB, downloaded once from GitHub).", Named<TextBlock>(bar, "LatexConsentText").Text);
        Assert.Equal("Download the Tectonic engine", AutomationProperties.GetName(Named<Button>(bar, "LatexDownload")));
        Assert.Equal("Not now", AutomationProperties.GetName(Named<Button>(bar, "LatexNotNow")));
        Assert.Empty(_builds.Opened);
        Assert.Equal(0, _tectonic.InstallCalls);

        Named<Button>(bar, "LatexNotNow").Command.Execute(null);
        Assert.Equal(ViewMode.Raw, tab.ViewMode);
        Assert.Equal("LaTeX: not compiled (Tectonic not downloaded)", tab.LatexStatusDisplay);
        Assert.Equal(0, _tectonic.InstallCalls);
    });

    [Fact]
    public Task The_error_panel_lists_named_rows_and_enter_opens_the_line() => _ui.RunAsync(async () =>
    {
        _tectonic.Installed = true;
        await using Shell shell = await StartAsync();
        string path = WriteTex();
        _builds.FailWith = [
            new LatexDiagnostic(LatexDiagnosticSeverity.Warning, LatexDiagnosticKind.Warning, "paper.tex", path, 2, "Reference `x' undefined"),
            new LatexDiagnostic(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, "paper.tex", path, 3, "Undefined control sequence"),
            new LatexDiagnostic(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, "amsmath.sty", null, 10, "Bad math environment"),
        ];
        (DocumentTabViewModel tab, _, PdfPreviewView pdf) = await OpenAsync(shell, path);
        await UntilAsync(() => pdf.Session.Status == LatexViewStatus.Failed, "the failed compile");
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);

        LatexErrorPanel panel = pdf.ErrorPanel;
        Assert.Equal(Visibility.Visible, panel.Visibility);
        Assert.Equal("2 errors, 1 warning", Named<TextBlock>(panel, "LatexProblemsSummary").Text);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(panel, "LatexProblemsSummary")));
        ListBox list = panel.Items;
        Assert.Equal("LaTeX errors and warnings", AutomationProperties.GetName(list));
        Assert.Equal(3, list.Items.Count);
        panel.UpdateLayout();
        string[] names = [.. Enumerable.Range(0, 3).Select(i => AutomationProperties.GetName((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(i)))];
        Assert.Equal(
            ["Error: paper.tex:3: Undefined control sequence", "Error: amsmath.sty:10: Bad math environment (not in a file Folio can open)", "Warning: paper.tex:2: Reference `x' undefined"],
            names);

        list.SelectedIndex = 1; // no file on disk: Enter does nothing
        Assert.False(panel.OpenSelected());

        // Every row has the Invoke pattern (assistive technology's default action; UI tests send no keys): it opens like Enter.
        var listPeer = (System.Windows.Automation.Peers.AutomationPeer)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(list);
        List<System.Windows.Automation.Peers.AutomationPeer> rows = listPeer.GetChildren();
        Assert.Equal(3, rows.Count);
        Assert.Equal("Error: paper.tex:3: Undefined control sequence", rows[0].GetName());
        var invoke = (System.Windows.Automation.Provider.IInvokeProvider)rows[0].GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke);
        invoke.Invoke();
        Assert.Equal(0, list.SelectedIndex);
        await UntilAsync(() => tab.ViewMode == ViewMode.Split, "Split for the reveal");
        // The editor page may take the reveal at once (it then reports its caret), or it is still pending.
        await UntilAsync(() => tab.PendingRevealLine == 3 || tab.ViewState.CaretLine == 3, "line 3 to be revealed");
    });

    private static T Named<T>(DependencyObject root, string automationId) where T : FrameworkElement =>
        Descendants(root).OfType<T>().First(e => AutomationProperties.GetAutomationId(e) == automationId);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>([root]);
        while (queue.Count > 0)
        {
            DependencyObject node = queue.Dequeue();
            yield return node;
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d) queue.Enqueue(d);
            }
        }
    }

    // ---- Fakes --------------------------------------------------------------------------------------------------------------------

    private sealed class FakeTectonic : ITectonicProvider
    {
        private int _calls;

        public TectonicRelease Release => TectonicRelease.Pinned;

        public bool Installed { get; set; }

        public bool IsInstalled => Installed;

        public int InstallCalls => Volatile.Read(ref _calls);

        public Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromException<string>(new TectonicInstallException("The tests never download Tectonic."));
        }
    }

    /// <summary>Builds that complete at once (on the thread pool, as the real service does) with a copy of a real compiled PDF.</summary>
    private sealed class FakeBuilds : ILatexBuildService
    {
        public List<FakeBuild> Opened { get; } = [];

        public FakeBuild? Last => Opened.LastOrDefault();

        public string? Pdf { get; set; }

        public LatexDiagnostic[]? FailWith { get; set; }

        public ILatexBuild Open(string texPath)
        {
            var build = new FakeBuild(this, texPath);
            Opened.Add(build);
            return build;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeBuild(FakeBuilds owner, string sourcePath) : ILatexBuild
    {
        private int _n;

        public string SourcePath { get; } = sourcePath;

        public LatexRoot Root { get; } = new(sourcePath, LatexRootSource.DocumentClass);

        public LatexCompileResult? LastResult { get; private set; }

        public bool IsBuilding => false;

        public event EventHandler<LatexCompileProgress>? Progress;

        public event EventHandler<LatexCompileResult>? Completed;

        public void RequestBuild(LatexBuildTrigger trigger)
        {
            if (owner.FailWith is { } diagnostics) Fail(diagnostics);
            else if (owner.Pdf is { } pdf) CompleteWith(pdf);
        }

        public void CompleteWith(string pdf)
        {
            string outDir = Path.Combine(Path.GetDirectoryName(SourcePath)!, "..", "out");
            Directory.CreateDirectory(outDir);
            string copy = Path.Combine(outDir, $"paper-{Interlocked.Increment(ref _n)}.pdf");
            File.Copy(pdf, copy, overwrite: true);
            Raise(new LatexCompileResult(LatexCompileStatus.Succeeded, SourcePath, outDir, copy, null, "Compiled.", [], null, [], [SourcePath], 0, 0,
                new LatexCompileTimings(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));
        }

        public void Fail(params LatexDiagnostic[] diagnostics) =>
            Raise(new LatexCompileResult(LatexCompileStatus.Failed, SourcePath, "out", null, null, "LaTeX reported errors.", diagnostics, null, [], [SourcePath], 1, 0,
                new LatexCompileTimings(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1))));

        private void Raise(LatexCompileResult result)
        {
            LastResult = result;
            Progress?.Invoke(this, new LatexCompileProgress(LatexCompilePhase.Compiling, "Running TeX"));
            Task.Run(() => Completed?.Invoke(this, result));
        }

        public void Dispose()
        {
        }
    }
}
