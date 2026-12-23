using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Session;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Tabs with real editors (folio-72m.22, ADR 0130-0133): <see cref="EditorHostService"/> + <see cref="WindowEditorHost"/>
/// in an off-screen, never-activated window, driven through the view models. Page edits go through the DevTools
/// protocol (synthetic input inside the page, no OS keystrokes or focus, ADR 0072, 0114).
/// </summary>
public sealed class TabEditorTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TestAppViewModel _app = new();
    private readonly RecordingLoggerFactory _logs = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-tabeditor-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _app.Dispose();
        _env.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    private sealed record Shell(Window Window, WindowViewModel Model, WindowEditorHost Host, EditorHostService Service) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Service.DisposeAsync();
            Window.Close();
        }
    }

    private async Task<Shell> StartAsync(int maxLiveEditors = EditorHostOptions.DefaultMaxLiveEditors, Func<PageRecovery>? recovery = null, IFolderEntryWatcher? servedFiles = null)
    {
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _app.App.Commands, "en-US")
        {
            ServedFiles = servedFiles,
        };
        var service = new EditorHostService(
            _env.Environment, context, _app.App.Commands, new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), _logs,
            new EditorHostOptions { MaxLiveEditors = maxLiveEditors, NewRecovery = recovery ?? (static () => new PageRecovery()) });
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio tab editor test",
            Width = 900,
            Height = 700,
            WindowStyle = WindowStyle.None,
            Content = panel,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        host.AttachPanel(panel); // Loaded already attached it; repeated calls are no-ops
        return new Shell(window, model, host, service);
    }

    private string CopyFixture(string folder, string name, string? asName = null)
    {
        Directory.CreateDirectory(_dir);
        string source = Path.Combine(RepoRoot(), "fixtures", folder, name);
        string target = Path.Combine(_dir, asName ?? name);
        File.Copy(source, target);
        return target;
    }

    private string WriteFile(string name, string text)
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }

    private static async Task<DocumentTabViewModel> OpenAsync(Shell shell, string path)
    {
        await shell.Model.OpenDocumentAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = shell.Model.ActiveTab!;
        // These tests drive the raw editor (Monaco), which a file opened with the default view.defaultMode (rendered,
        // ADR 0733) hides; they ask for Raw explicitly, as a user pressing Ctrl+1 would.
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        return tab;
    }

    private static async Task<TabEditor> RenderedAsync(Shell shell, DocumentTabViewModel tab)
    {
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        using var timeout = new CancellationTokenSource(EditorHarness.Timeout);
        await editor.WaitForRenderCompleteAsync(timeout.Token);
        return editor;
    }

    /// <summary>The page model's text, LF-normalized (doc.getText returns it with the model's single EOL, ADR 0120).</summary>
    private static async Task<string> PageTextAsync(TabEditor editor)
    {
        DocGetTextResult result = await Task.Run(() => editor.View.Endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = editor.Session.DocId }));
        return LfText.Normalize(result.Content);
    }

    private static Task<string> CdpAsync(EditorWebView view, string method, object parameters) => Cdp.CallAsync(view, method, parameters);

    /// <summary>
    /// Types <paramref name="text"/> at the start of the document through DevTools input (synthetic events inside
    /// the page; the window is not activated and no OS input is sent).
    /// </summary>
    private static async Task TypeAtStartAsync(TabEditor editor, string text)
    {
        EditorWebView core = editor.View;
        await CdpAsync(core, "Emulation.setFocusEmulationEnabled", new { enabled = true });
        JsonElement point = await Cdp.EvaluateAsync(core,
            "(() => { const r = document.querySelector('.monaco-editor .view-lines').getBoundingClientRect(); return { x: r.left + 40, y: r.top + 5 }; })()");
        double x = point.GetProperty("x").GetDouble(), y = point.GetProperty("y").GetDouble();
        foreach (string type in new[] { "mousePressed", "mouseReleased" })
        {
            await CdpAsync(core, "Input.dispatchMouseEvent", new { type, x, y, button = "left", clickCount = 1 });
        }

        // The synthetic click does not always land focus in Monaco (seen on a restored editor scrolled to line 120 at zoom
        // 1.2), so put focus in Monaco's own input element explicitly and fail loudly if that did not work. What is under
        // test is that the edit and the caret move reach Core, not how focus got there.
        JsonElement focused = await Cdp.EvaluateAsync(core,
            "(() => { const input = document.querySelector('.monaco-editor .native-edit-context, .monaco-editor textarea'); " +
            "if (input) input.focus(); const a = document.activeElement; return !!a && !!a.closest('.monaco-editor'); })()");
        if (!focused.GetBoolean()) throw new InvalidOperationException("Could not put focus in the Monaco editor before typing.");

        // Ctrl+Home, then the text.
        await CdpAsync(core, "Input.dispatchKeyEvent", new { type = "rawKeyDown", key = "Home", code = "Home", windowsVirtualKeyCode = 36, modifiers = 2 });
        await CdpAsync(core, "Input.dispatchKeyEvent", new { type = "keyUp", key = "Home", code = "Home", windowsVirtualKeyCode = 36, modifiers = 2 });
        await CdpAsync(core, "Input.insertText", new { text });
    }

    private static Task UntilAsync(Func<bool> condition, string what) => UntilAsync(condition, () => what);

    /// <summary>Waits for an asynchronous <paramref name="condition"/> (one evaluated on the WebView2 thread, ADR 0135).</summary>
    private static async Task UntilAsync(Func<Task<bool>> condition, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!await condition())
        {
            if (sw.Elapsed > EditorHarness.Timeout) throw new TimeoutException("Timed out waiting for " + what);
            await Task.Delay(10);
        }
    }

    /// <summary>Waits for <paramref name="condition"/>; <paramref name="what"/> is evaluated on timeout so the message shows the state reached.</summary>
    private static async Task UntilAsync(Func<bool> condition, Func<string> what)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > EditorHarness.Timeout) throw new TimeoutException("Timed out waiting for " + what());
            await Task.Delay(10);
        }
    }

    /// <summary>Time until the shown page painted a frame (rAF runs only in a visible page, ADR 0124).</summary>
    private static async Task<TimeSpan> PaintedAsync(TabEditor editor, long start)
    {
        await Cdp.EvaluateAsync(editor.View, "new Promise(r => requestAnimationFrame(() => r(1)))");
        return Stopwatch.GetElapsedTime(start);
    }

    [Fact]
    public Task Opening_a_file_creates_its_editor_and_renders_the_text_with_the_stamped_build_id() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = WriteFile("hello.md", "# Hello\r\n\r\nFrom Core.\r\n");
        long start = Stopwatch.GetTimestamp();
        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);
        Output?.WriteLine($"open to render-complete: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms (cold browser process)");

        Assert.Equal("# Hello\n\nFrom Core.\n", (await PageTextAsync(editor)));
        JsonElement shown = await Cdp.EvaluateAsync(editor.View, "document.querySelector('.view-lines').innerText");
        Assert.Contains("From Core.", shown.GetString()!.Replace('\u00a0', ' '), StringComparison.Ordinal); // Monaco renders spaces as NBSP
        Assert.Same(editor, Assert.Single(shell.Host.Editors));
        Assert.Contains(editor, Automation.AutomationSurfaces.VisibleIn(shell.Window));
        Assert.NotNull(await editor.CaptureAsync(CancellationToken.None));

        // Host and page carry one build id (ADR 0133): the page's hello matched, so no mismatch was reported.
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("differs from host build", StringComparison.Ordinal));
        Assert.StartsWith("https://app.folio.invalid/editor.html?build=" + Uri.EscapeDataString(BuildInfo.Id), await editor.View.InvokeAsync(c => c.Source), StringComparison.Ordinal);
        Assert.NotEqual("dev", BuildInfo.Id);
    });

    /// <summary>
    /// SPEC 4.1 relative chart data, end to end (folio-7aq.20, ADR 0310): a saved document's Vega-Lite chart with
    /// <c>"data":{"url":"data.csv"}</c> renders in the real page from the file next to it (chart worker -> page -> bridge
    /// <c>content.readData</c> -> <see cref="BridgeSession"/> -> Core), and one with <c>../outside.csv</c> becomes an
    /// inline error box although that file exists. No request reaches the request filter for either.
    /// </summary>
    [Fact]
    public Task A_chart_reads_its_data_file_next_to_the_document_and_a_parent_path_is_an_error_box() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        const string spec = "{{\"width\":150,\"height\":100,\"data\":{{\"url\":\"{0}\"}},\"mark\":\"point\"," +
            "\"encoding\":{{\"x\":{{\"field\":\"Horsepower\",\"type\":\"quantitative\"}},\"y\":{{\"field\":\"Miles_per_Gallon\",\"type\":\"quantitative\"}}}}}}";
        string doc = "# Data\n\n```vega-lite\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, spec, "data.csv") +
            "\n```\n\n```vega-lite\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, spec, "../outside.csv") + "\n```\n";
        Directory.CreateDirectory(Path.Combine(_dir, "doc"));
        string path = WriteFile(Path.Combine("doc", "charts.md"), doc);
        CopyFixture(Path.Combine("markdown", "data"), "cars.csv", Path.Combine("doc", "data.csv"));
        CopyFixture(Path.Combine("markdown", "data"), "cars.csv", "outside.csv");

        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        async Task<JsonElement> StateAsync() => await Cdp.EvaluateAsync(editor.View,
            "JSON.stringify({ done: document.querySelectorAll('#folio-preview .folio-vega[data-folio-block-state=\"done\"] > svg').length, " +
            "pending: document.querySelectorAll('#folio-preview [data-folio-block-state=\"pending\"]').length, " +
            "texts: [...document.querySelectorAll('#folio-preview .folio-vega svg text')].map(t => t.textContent), " +
            "errors: [...document.querySelectorAll('#folio-preview .folio-vega.folio-block-error')].map(e => e.textContent) })");
        await UntilAsync(async () =>
        {
            using JsonDocument s = JsonDocument.Parse((await StateAsync()).GetString()!);
            return s.RootElement.GetProperty("done").GetInt32() + s.RootElement.GetProperty("errors").GetArrayLength() == 2;
        }, "both charts to settle");
        await RenderedAsync(shell, tab);

        using JsonDocument state = JsonDocument.Parse((await StateAsync()).GetString()!);
        JsonElement root = state.RootElement;
        Output?.WriteLine($"page: {root}");
        Assert.Equal(1, root.GetProperty("done").GetInt32());
        Assert.Equal(0, root.GetProperty("pending").GetInt32());
        Assert.Contains("Horsepower", root.GetProperty("texts").EnumerateArray().Select(t => t.GetString()));
        string error = Assert.Single(root.GetProperty("errors").EnumerateArray()).GetString()!;
        Assert.Contains("cannot load data from ../outside.csv", error, StringComparison.Ordinal);
        Assert.Contains("outside the document's folder", error, StringComparison.Ordinal);
        Assert.False(tab.IsDirty);
    });

    /// <summary>
    /// A chart follows its data file, end to end (folio-dw5, ADR 0310 addendum): the file is replaced on disk, the real folder watcher
    /// sees it, and the real page draws that chart again while the other chart and the document stay as they are.
    /// </summary>
    [Fact]
    public Task A_chart_is_drawn_again_when_its_data_file_is_replaced_on_disk() => ui.RunAsync(async () =>
    {
        await using var watcher = new FolderEntryWatcher();
        await using Shell shell = await StartAsync(servedFiles: watcher);
        static string Chart(string url) =>
            "```vega-lite\n{\"data\":{\"url\":\"" + url + "\"},\"mark\":\"bar\",\"encoding\":{\"y\":{\"field\":\"name\",\"type\":\"nominal\"},\"x\":{\"field\":\"n\",\"type\":\"quantitative\"}}}\n```\n";
        string data = WriteFile("a.csv", "name,n\nant,1\n");
        WriteFile("b.csv", "name,n\nbee,1\n");
        string path = WriteFile("charts.md", "# Data\n\n" + Chart("a.csv") + "\n" + Chart("b.csv"));
        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        async Task<bool> ShowsAsync(int chart, string name) => (await Cdp.EvaluateAsync(editor.View,
            $"[...(document.querySelectorAll('#folio-preview .folio-vega')[{chart}]?.querySelectorAll('svg text') ?? [])].some(t => t.textContent === '{name}')")).GetBoolean();
        await UntilAsync(async () => await ShowsAsync(0, "ant") && await ShowsAsync(1, "bee"), "both charts");
        await Cdp.EvaluateAsync(editor.View, "document.querySelectorAll('#folio-preview .folio-vega > svg').forEach(s => { s.dataset.seen = '1'; }); 1");

        string next = WriteFile("a.csv.tmp", "name,n\ncat,1\n");
        File.Move(next, data, overwrite: true);
        await UntilAsync(() => ShowsAsync(0, "cat"), "the chart to be drawn from the new file");
        JsonElement seen = await Cdp.EvaluateAsync(editor.View, "[...document.querySelectorAll('#folio-preview .folio-vega > svg')].map(s => s.dataset.seen ?? '').join()");
        Assert.Equal(",1", seen.GetString());
        Assert.False(tab.IsDirty);
    });

    /// <summary>
    /// A page that cannot open the document (ADR 0854): the reopen is tried twice, then the window shows why in place of the page,
    /// nobody can type into it, and the text typed before is in Core. The page is broken from outside: creating the page's
    /// version map throws, and an out-of-step event makes the host reopen it.
    /// </summary>
    [Fact]
    public Task A_page_that_cannot_open_the_document_is_replaced_by_the_failure_panel_and_no_text_is_lost() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        DocumentTabViewModel tab = await OpenAsync(shell, WriteFile("broken.md", "one\n"));
        TabEditor editor = await RenderedAsync(shell, tab);
        await TypeAtStartAsync(editor, "Y");
        await UntilAsync(() => tab.IsDirty, "the typed text in Core");

        string outOfStep = JsonSerializer.Serialize(new
        {
            v = 1, id = "w-test-1", kind = "event", type = "doc.changed",
            payload = new
            {
                docId = editor.Session.DocId, baseVersion = 900, version = 901, altVersionId = 901, origin = "host",
                changes = new[] { new { range = new { startLine = 1, startColumn = 1, endLine = 1, endColumn = 1 }, text = "" } },
            },
        });
        await Cdp.EvaluateAsync(editor.View,
            "(() => { const set = Map.prototype.set; Map.prototype.set = function (k, v) { " +
            "if (typeof k === 'number' && typeof v === 'number') throw new Error('broken by the test'); return set.call(this, k, v); }; " +
            "window.chrome.webview.postMessage(" + outOfStep + "); return 1; })()");

        await UntilAsync(() => editor.Session.OpenFailure is not null, "the failure to be reported");
        Assert.Contains("broken by the test", string.Join(" ", _logs.Messages), StringComparison.Ordinal);
        Assert.Equal(Visibility.Collapsed, editor.View.Visibility);
        var panel = (EditorHostPanel)shell.Window.Content;
        var failure = Assert.Single(panel.Children.OfType<System.Windows.Controls.TextBlock>());
        Assert.Contains("could not open this document", failure.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, failure.Visibility);
        shell.Host.Update(); // showing the tab again does not bring the page back
        Assert.Equal(Visibility.Collapsed, editor.View.Visibility);
        Assert.Equal("Yone\n", tab.Document.Text);
        Assert.True(await tab.SaveAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Yone\n", await File.ReadAllTextAsync(tab.FilePath!, TestContext.Current.CancellationToken));
    });

    /// <summary>
    /// A page that crashed too often (ADR 0865): here one crash is already too many. The shown tab says so, keeps its text, saves,
    /// and comes back when asked. The hidden tab of the same crash is not loaded until it is shown, and then without a word.
    /// The renderers are ended once.
    /// </summary>
    [Fact]
    public Task A_page_that_crashed_too_often_is_replaced_by_a_notice_and_comes_back_when_asked() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync(recovery: static () => new PageRecovery(maxReloads: 0));
        DocumentTabViewModel hidden = await OpenAsync(shell, WriteFile("other.md", "other\n"));
        TabEditor hiddenEditor = await RenderedAsync(shell, hidden);
        DocumentTabViewModel tab = await OpenAsync(shell, WriteFile("crash.md", "one\n"));
        TabEditor editor = await RenderedAsync(shell, tab);
        await TypeAtStartAsync(editor, "Y");
        await UntilAsync(() => tab.IsDirty, "the typed text in Core");

        int[] renderers = await _env.Environment.InvokeAsync(e => e.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer).Select(p => p.ProcessId).ToArray());
        foreach (int pid in renderers) Process.GetProcessById(pid).Kill(); // this test's own browser

        await UntilAsync(() => editor.Session.IsPageStopped, "the stop to be reported");
        var panel = (EditorHostPanel)shell.Window.Content;
        PageStoppedNotice notice = Assert.Single(panel.Children.OfType<PageStoppedNotice>());
        Assert.Contains("Folio has your text", notice.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, notice.Visibility);
        Assert.Equal(Visibility.Collapsed, editor.View.Visibility);
        Assert.Equal("Yone\n", tab.Document.Text);
        Assert.True(await tab.SaveAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Yone\n", await File.ReadAllTextAsync(tab.FilePath!, TestContext.Current.CancellationToken));

        // The other tab: nothing said, nothing loaded, until it is shown.
        await UntilAsync(() => !hiddenEditor.Session.IsDocumentOpen, "the hidden page to be known as gone");
        Assert.False(hiddenEditor.Session.IsPageStopped);
        shell.Model.ActiveTab = hidden;
        Assert.Equal(Visibility.Collapsed, notice.Visibility);
        await UntilAsync(() => hiddenEditor.Session.IsDocumentOpen, "the hidden tab's page to load when shown");
        Assert.Equal("other\n", await PageTextAsync(hiddenEditor));

        shell.Model.ActiveTab = tab;
        Assert.Equal(Visibility.Visible, notice.Visibility);
        Assert.False(editor.Session.IsDocumentOpen);
        notice.TryAgainButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await UntilAsync(() => editor.Session.IsDocumentOpen, "the page to come back");
        Assert.Empty(panel.Children.OfType<PageStoppedNotice>());
        Assert.Equal(Visibility.Visible, editor.View.Visibility);
        Assert.Equal("Yone\n", await PageTextAsync(editor));
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    [Fact]
    public Task A_view_mode_change_reaches_the_page_and_a_restored_mode_is_applied_after_open() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = WriteFile("modes.md", "# Modes\n");
        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);

        async Task<string> PageModeAsync() =>
            (await Cdp.EvaluateAsync(editor.View, "document.getElementById('app').dataset.folioViewMode")).GetString()!;

        async Task<bool> PaneShownAsync(string id) =>
            (await Cdp.EvaluateAsync(editor.View, $"!document.getElementById('{id}').hidden")).GetBoolean();

        Assert.Equal("raw", await PageModeAsync());
        Assert.False(await PaneShownAsync("folio-preview"));

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
        await UntilAsync(async () => await PageModeAsync() == "split", "view.setMode split to reach the page");
        Assert.True(await PaneShownAsync("folio-editor"));
        Assert.True(await PaneShownAsync("folio-preview"));

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        await UntilAsync(async () => await PageModeAsync() == "rendered", "view.setMode rendered to reach the page");
        Assert.False(await PaneShownAsync("folio-editor"));
        Assert.True(await PaneShownAsync("folio-preview"));

        // The page keeps its text and Core is untouched by a layout change.
        Assert.Equal("# Modes\n", await PageTextAsync(editor));
        Assert.False(tab.IsDirty);

        // A renderer crash reloads the page in raw; the host re-sends the tab's mode right after doc.open.
        // In Rendered mode render-complete also waits for the preview's render.completed (ADR 0215), so wait for it
        // first: "the crash to be noticed" below needs a complete state to fall from.
        await RenderedAsync(shell, tab);
        int[] renderers = await _env.Environment.InvokeAsync(e => e.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer).Select(p => p.ProcessId).ToArray());
        foreach (int pid in renderers) Process.GetProcessById(pid).Kill();
        await UntilAsync(() => !editor.Session.IsRenderComplete, "the crash to be noticed");
        await RenderedAsync(shell, tab);
        await UntilAsync(async () => await PageModeAsync() == "rendered", "the restored mode to be applied after the reload");

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        await UntilAsync(async () => await PageModeAsync() == "raw", "view.setMode raw to reach the page");
        Assert.True(await PaneShownAsync("folio-editor"));
    });

    [Fact]
    public Task An_edit_in_the_page_saves_byte_exact_and_survives_a_renderer_crash() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = CopyFixture("encoding", "mixed-line-endings.md", "mixed.md");
        byte[] original = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);

        await TypeAtStartAsync(editor, "Edited: ");
        // Typing is a sequence of doc.changed events; wait for the whole insertion, not just the first character
        // (CI run after the merge saw "Ed" when IsDirty first turned true).
        await UntilAsync(() => tab.Document.Text.StartsWith("Edited: ", StringComparison.Ordinal), "the whole page edit to reach Core");
        Assert.True(tab.IsDirty);
        Assert.False(TestWindows.ForegroundIsOurs(), "Editing through DevTools input made a test window the foreground window.");
        Assert.StartsWith("Edited: ", tab.Document.Text, StringComparison.Ordinal);

        // A renderer crash: the page comes back from Core's text, the edit included.
        int[] renderers = await _env.Environment.InvokeAsync(e => e.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer).Select(p => p.ProcessId).ToArray());
        Assert.NotEmpty(renderers);
        foreach (int pid in renderers) Process.GetProcessById(pid).Kill();
        await UntilAsync(() => !editor.Session.IsRenderComplete, "the crash to be noticed");
        await RenderedAsync(shell, tab);
        Assert.Equal(LfText.Of(tab.Document), (await PageTextAsync(editor)));
        Assert.StartsWith("Edited: ", (await PageTextAsync(editor)), StringComparison.Ordinal);
        Assert.True(tab.IsDirty);

        // Save: flushed and hash-checked against the page, then written with every original terminator.
        Assert.True(await tab.SaveAsync());
        byte[] saved = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal([.. Encoding.UTF8.GetBytes("Edited: "), .. original], saved);
        Assert.False(tab.IsDirty);
    });

    /// <summary>
    /// A click on a task checkbox in the rendered preview (folio-7aq.12, ADR 0280-0283) is one ordinary edit in the page:
    /// the tab turns unsaved through <c>doc.changed</c>, the file is not touched until Save, and Save writes the file
    /// with exactly the one character changed and every original line terminator (the mixed-EOL fixture).
    /// </summary>
    [Fact]
    public Task Clicking_a_task_checkbox_in_the_preview_marks_the_tab_unsaved_and_Save_changes_only_that_character() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = CopyFixture("encoding", "mixed-line-endings.md", "tasks-mixed.md");
        byte[] original = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = await OpenAsync(shell, path);
        TabEditor editor = await RenderedAsync(shell, tab);

        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
        await UntilAsync(async () => (await Cdp.EvaluateAsync(editor.View,
            "document.querySelectorAll('#folio-preview input[data-task-marker]:not(:disabled)').length")).GetInt32() == 1, "the enabled task checkbox to appear");
        Assert.False(tab.IsDirty);

        // The page's own click handler (synthetic DOM click inside the page; no OS input, ADR 0072, 0114).
        await Cdp.EvaluateAsync(editor.View, "document.querySelector('#folio-preview input[data-task-marker]').click()");
        await UntilAsync(() => tab.IsDirty, "the toggle to reach Core as a page edit");
        await UntilAsync(async () => (await Cdp.EvaluateAsync(editor.View,
            "document.querySelector('#folio-preview input[data-task-marker]').hasAttribute('checked')")).GetBoolean(), "the preview to show the item checked");
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)); // nothing is written until Save
        Assert.Contains("- [x] a task item", tab.Document.Text, StringComparison.Ordinal);

        Assert.True(await tab.SaveAsync());
        byte[] expected = (byte[])original.Clone();
        byte[] needle = Encoding.UTF8.GetBytes("- [ ] a task item");
        int at = expected.AsSpan().IndexOf(needle);
        Assert.True(at >= 0, "the fixture must hold the task item");
        expected[at + 3] = (byte)'x';
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(tab.IsDirty);
    });

    [Fact]
    public Task Twenty_tabs_keep_eight_live_editors_and_a_disposed_tab_comes_back_with_its_text() => ui.RunAsync(async () =>
    {
        const int Count = 20;
        await using Shell shell = await StartAsync();
        string body = string.Concat(Enumerable.Repeat("A line of Markdown text for the tab test.\r\n", 200));
        var tabs = new List<DocumentTabViewModel>();
        var openTimes = new List<double>();
        for (int i = 0; i < Count; i++)
        {
            string path = WriteFile($"tab{i:00}.md", $"# Tab {i}\r\n" + body);
            long start = Stopwatch.GetTimestamp();
            DocumentTabViewModel tab = await OpenAsync(shell, path);
            await RenderedAsync(shell, tab);
            openTimes.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            tabs.Add(tab);
        }

        Assert.Equal(EditorHostOptions.DefaultMaxLiveEditors, shell.Service.LiveEditors.Count);
        Assert.All(tabs.TakeLast(8), t => Assert.NotNull(shell.Service.Find(t)));
        Assert.All(tabs.Take(Count - 8), t => Assert.Null(shell.Service.Find(t)));
        Assert.Equal(8, shell.Host.Editors.Count);

        string hiddenAwake = await MemoryTests.MeasureAsync(_env.Environment);

        // Switch between live tabs (hidden, not yet suspended).
        var switchTimes = new List<double>();
        foreach (DocumentTabViewModel tab in tabs.Skip(Count - 8).Take(4))
        {
            long start = Stopwatch.GetTimestamp();
            shell.Model.ActiveTab = tab;
            switchTimes.Add((await PaintedAsync(shell.Service.Find(tab)!, start)).TotalMilliseconds);
        }

        // Suspend the hidden ones now rather than after the 30 s delay, and measure again.
        foreach (TabEditor hidden in shell.Service.LiveEditors.Where(e => !e.IsShown)) await hidden.View.TrySuspendAsync();
        string suspended = await MemoryTests.MeasureAsync(_env.Environment);
        DocumentTabViewModel suspendedTab = tabs[Count - 1];
        long resumeStart = Stopwatch.GetTimestamp();
        shell.Model.ActiveTab = suspendedTab;
        double resumeMs = (await PaintedAsync(shell.Service.Find(suspendedTab)!, resumeStart)).TotalMilliseconds;

        // Back to a tab whose editor was disposed: a new one, from Core's text.
        DocumentTabViewModel first = tabs[0];
        long back = Stopwatch.GetTimestamp();
        shell.Model.ActiveTab = first;
        TabEditor recreated = await RenderedAsync(shell, first);
        double backMs = Stopwatch.GetElapsedTime(back).TotalMilliseconds;
        Assert.StartsWith("# Tab 0\n", (await PageTextAsync(recreated)), StringComparison.Ordinal);
        Assert.Equal(8, shell.Service.LiveEditors.Count);

        Output?.WriteLine($"tab open to render-complete: first {openTimes[0]:0} ms, then median {Median(openTimes.Skip(1)):0} ms, max {openTimes.Skip(1).Max():0} ms");
        Output?.WriteLine($"switch to a live hidden tab, to first painted frame: median {Median(switchTimes):0} ms, max {switchTimes.Max():0} ms");
        Output?.WriteLine($"switch to a suspended tab, to first painted frame: {resumeMs:0} ms");
        Output?.WriteLine($"switch back to a disposed tab, to render-complete: {backMs:0} ms");
        Output?.WriteLine($"{Count} tabs, cap 8, 7 hidden awake: {hiddenAwake}");
        Output?.WriteLine($"{Count} tabs, cap 8, hidden suspended: {suspended}");
    });

    [Fact]
    public Task Closing_a_tab_disposes_its_editor_and_view_state_reaches_the_tab() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        DocumentTabViewModel a = await OpenAsync(shell, WriteFile("a.md", "one\ntwo\nthree\n"));
        TabEditor editor = await RenderedAsync(shell, a);
        await TypeAtStartAsync(editor, "x");
        await UntilAsync(() => a.ViewState.CaretColumn == 2 && a.ViewState.CaretLine == 1, "the caret position from view.state");

        DocumentTabViewModel b = await OpenAsync(shell, WriteFile("b.md", "b\n"));
        await RenderedAsync(shell, b);
        Assert.Equal(2, shell.Service.LiveEditors.Count);
        Assert.False(editor.IsShown);

        Assert.True(await a.SaveAsync());
        Assert.True(await shell.Model.CloseTabAsync(a, TestContext.Current.CancellationToken));
        await UntilAsync(() => shell.Service.Find(a) is null, "the editor to be released");
        Assert.Single(shell.Host.Editors);
        // Release is immediate; disposing the WebView2 completes asynchronously (seen on CI). A leak still fails here
        // when the wait times out.
        await UntilAsync(() => !editor.View.HasWebView, "the released editor's WebView2 to be disposed");
    });

    [Fact]
    public Task A_new_tab_reports_Ln_1_Col_1_at_once_and_a_saved_view_state_round_trips_through_Monaco() => ui.RunAsync(async () =>
    {
        // folio-72m.26 and folio-72m.24: no caret movement at all, and the tab still gets a position (the status bar's
        // Ln/Col binds to Tab.ViewState); then caret, scroll position and zoom from a (session) TabViewState go into a
        // fresh editor, show up in the page, and come back out through view.state.
        await using Shell shell = await StartAsync(maxLiveEditors: 1);
        string body = string.Concat(Enumerable.Repeat("A line of text for the view state test.\n", 250));
        DocumentTabViewModel a = await OpenAsync(shell, WriteFile("a.md", body));
        TabEditor first = await RenderedAsync(shell, a);
        await UntilAsync(() => a.ViewState.CaretLine == 1 && a.ViewState.CaretColumn == 1, "the first view.state (Ln 1, Col 1)");
        Assert.NotEmpty(a.ViewState.Blobs);

        // Opening another tab disposes a's editor (cap 1); its saved state is the only thing that brings it back.
        DocumentTabViewModel b = await OpenAsync(shell, WriteFile("b.md", "b\n"));
        await RenderedAsync(shell, b);
        await UntilAsync(() => shell.Service.Find(a) is null, "a's editor to be released");

        var caret = new Position { Line = 120, Column = 5 };
        var saved = new EditorViewState
        {
            Cursor = caret,
            Selections = [new Selection { Anchor = caret, Active = caret }],
            FirstVisibleLine = 90,
            ScrollTop = 1900,
            Zoom = 1.2,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        };
        // A session saved since ADR 0734 carries the tab's own zoom in the "zoom" blob; the page's zoom in the monaco blob alone is
        // only adopted by session restore for older sessions (AdoptPageZoomFromOlderSession).
        a.ViewState = EditorViewStates.WithContentZoom(EditorViewStates.ToTabViewState(saved, new TabViewState()), 1.2);

        shell.Model.ActiveTab = a;
        TabEditor restored = await RenderedAsync(shell, a);
        Assert.NotSame(first, restored);
        // The page reports what it really restored (view.state right after the open). The seeded first visible line (90)
        // is deliberately not what 1900 px of scroll gives, so a report from the page is what changes the tab's state;
        // a page that ignored the restore would report Ln 1.
        await UntilAsync(() => a.ViewState.FirstVisibleLine is { } line && line != 90, "the restored page's own view.state");
        Assert.Equal(120, a.ViewState.CaretLine);
        Assert.Equal(5, a.ViewState.CaretColumn);
        EditorViewState reported = EditorViewStates.ToEditorViewState(a.ViewState, 1.0)!;
        Assert.Equal(1.2, reported.Zoom);
        Assert.InRange(reported.ScrollTop, 1800, 2000);
        Assert.InRange(a.ViewState.FirstVisibleLine ?? -1, 70, 100);

        // And back out: the caret moves (typing at the start, the same synthetic input as the test above) and the new
        // position reaches the tab; the zoom stays in the stored page state.
        await TypeAtStartAsync(restored, "x");
        await UntilAsync(() => a.ViewState.CaretLine == 1 && a.ViewState.CaretColumn == 2,
            () => $"the caret after typing to reach the tab (tab has Ln {a.ViewState.CaretLine}, Col {a.ViewState.CaretColumn}; text starts \"{a.Document.Text[..Math.Min(12, a.Document.Text.Length)]}\")");
        EditorViewState back = EditorViewStates.ToEditorViewState(a.ViewState, 1.0)!;
        Assert.Equal(1.2, back.Zoom);
        Assert.False(TestWindows.ForegroundIsOurs(), "Driving the page made a test window the foreground window.");
    });

    /// <summary>A second window on the same app view model and editor service (moves between windows).</summary>
    private async Task<Shell> StartSecondWindowAsync(EditorHostService service)
    {
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio tab editor test (second window)",
            Width = 900,
            Height = 700,
            WindowStyle = WindowStyle.None,
            Content = panel,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        host.AttachPanel(panel);
        return new Shell(window, model, host, service);
    }

    /// <summary>The page text, or null while the page cannot answer (it is being reopened from Core).</summary>
    private static async Task<string?> PageTextOrNullAsync(TabEditor editor)
    {
        try
        {
            return await PageTextAsync(editor);
        }
        catch (BridgeException)
        {
            return null;
        }
    }

    private static async Task PressCtrlEndAsync(TabEditor editor)
    {
        EditorWebView core = editor.View;
        await CdpAsync(core, "Emulation.setFocusEmulationEnabled", new { enabled = true });
        JsonElement point = await Cdp.EvaluateAsync(core,
            "(() => { const r = document.querySelector('.monaco-editor .view-lines').getBoundingClientRect(); return { x: r.left + 40, y: r.top + 5 }; })()");
        double x = point.GetProperty("x").GetDouble(), y = point.GetProperty("y").GetDouble();
        foreach (string type in new[] { "mousePressed", "mouseReleased" })
        {
            await CdpAsync(core, "Input.dispatchMouseEvent", new { type, x, y, button = "left", clickCount = 1 });
        }

        await CdpAsync(core, "Input.dispatchKeyEvent", new { type = "rawKeyDown", key = "End", code = "End", windowsVirtualKeyCode = 35, modifiers = 2 });
        await CdpAsync(core, "Input.dispatchKeyEvent", new { type = "keyUp", key = "End", code = "End", windowsVirtualKeyCode = 35, modifiers = 2 });
    }

    /// <summary>The text of the lines Monaco currently renders (NBSP back to spaces).</summary>
    private static async Task<string[]> RenderedLinesAsync(TabEditor editor)
    {
        JsonElement lines = await Cdp.EvaluateAsync(editor.View,
            "Array.from(document.querySelectorAll('.monaco-editor .view-line')).map(e => e.textContent)");
        return [.. lines.EnumerateArray().Select(l => l.GetString()!.Replace(' ', ' '))];
    }

    [Fact]
    public Task A_tab_moved_to_another_window_gets_a_new_editor_there_with_Cores_text_view_state_and_its_last_edit() => ui.RunAsync(async () =>
    {
        await using Shell first = await StartAsync();
        await using Shell second = await StartSecondWindowAsync(first.Service);
        string body = string.Concat(Enumerable.Range(1, 300).Select(i => $"Line {i}\r\n"));
        await OpenAsync(first, WriteFile("stay.md", "# Stays\r\n"));
        DocumentTabViewModel tab = await OpenAsync(first, WriteFile("moved.md", body));
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        TabEditor before = await RenderedAsync(first, tab);

        // Caret to the end (scrolls there); the page reports it with view.state.
        await PressCtrlEndAsync(before);
        await UntilAsync(() => tab.ViewState.CaretLine >= 300, "the caret position at the end from view.state");
        Folio.Core.Session.TabViewState state = tab.ViewState;
        // The page state the new editor opens with (folio-a8y: a report sent while the smooth scroll had not run had scrollTop 0).
        Output?.WriteLine($"view state handed over: {state.Blobs.GetValueOrDefault(EditorViewStates.MonacoBlob)}");

        // Type and move at once: the edit is still on its way from the old page when the tab leaves the window, so the
        // old editor must hand it over before it goes (ADR 0140).
        await CdpAsync(before.View, "Input.insertText", new { text = "Z" });
        _app.App.MoveTabToWindow(tab, second.Model, 0);
        Assert.Same(second.Model, _app.App.Windows.Single(w => w.Tabs.Contains(tab)));

        TabEditor after = await RenderedAsync(second, tab);
        Assert.NotSame(before, after);
        Assert.Same(second.Host, after.Owner);
        Assert.Same(after, second.Service.Find(tab));
        Assert.Contains(after, Automation.AutomationSurfaces.VisibleIn(second.Window));
        await UntilAsync(() => !before.View.HasWebView, "the old editor to be drained and disposed");
        Assert.DoesNotContain(before, first.Host.Editors);
        Assert.Single(first.Host.Editors); // stay.md's

        // Core kept the edit typed just before the move; the new page shows Core's text.
        await UntilAsync(() => tab.Document.Text.Contains('Z', StringComparison.Ordinal), "the last edit to reach Core");
        Assert.True(tab.IsDirty);
        await UntilAsync(() => after.Session.Version > 0 && after.Session.IsRenderComplete, "the new page to settle");
        Assert.Equal(LfText.Of(tab.Document), await PageTextAsync(after));

        // The new page opened where the old one was: scrolled to the end, not at line 1.
        Assert.Equal(state.CaretLine, tab.ViewState.CaretLine);
        string[] lines = await RenderedLinesAsync(after);
        Output?.WriteLine($"new page: {tab.ViewState.Blobs.GetValueOrDefault(EditorViewStates.MonacoBlob)}; lines {lines.FirstOrDefault()}..{lines.LastOrDefault()}");
        Assert.Contains("Line 300", lines);
        Assert.DoesNotContain("Line 1", lines);
        Assert.Equal(Folio.ViewModels.Documents.ViewMode.Raw, tab.ViewMode);
        Assert.False(TestWindows.ForegroundIsOurs(), "Moving a tab made a test window the foreground window.");
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("did not confirm its last edits", StringComparison.Ordinal));

        // Merging back: the tab returns to the first window with a new editor again and nothing lost.
        _app.App.NotifyWindowActivated(first.Model);
        Assert.Equal(1, _app.App.MergeAllWindows());
        Assert.Contains(tab, first.Model.Tabs);
        first.Model.ActiveTab = tab;
        TabEditor merged = await RenderedAsync(first, tab);
        Assert.Same(first.Host, merged.Owner);
        Assert.Equal(LfText.Of(tab.Document), await PageTextAsync(merged));
    });

    [Fact]
    public Task Host_edits_sent_to_a_suspended_page_are_applied_and_a_burst_reloads_from_Core_without_losing_edits() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        DocumentTabViewModel hidden = await OpenAsync(shell, WriteFile("hidden.md", "one\r\ntwo\r\n"));
        TabEditor editor = await RenderedAsync(shell, hidden);
        DocumentTabViewModel shown = await OpenAsync(shell, WriteFile("shown.md", "shown\r\n"));
        await RenderedAsync(shell, shown);
        Assert.False(editor.IsShown);
        Assert.True(await editor.View.TrySuspendAsync(), "The hidden page could not be suspended.");
        Assert.True(await editor.View.IsSuspendedAsync());

        // One edit from Folio's side (an agent's rewrite, an auto-reload) while the page sleeps: doc.applyEdits, which
        // the transport delivers after resuming the page (ADR 0091). Nothing is read from the page before the echo, so
        // nothing else could have woken it.
        long version = editor.Session.Version;
        hidden.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "Agent: ")]);
        await UntilAsync(() => editor.Session.Version == version + 1, "the suspended page to apply and echo the host edit");
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("Reloading the editor of hidden.md", StringComparison.Ordinal));
        Assert.Equal(LfText.Of(hidden.Document), await PageTextAsync(editor));

        // It goes back to sleep after the quiet period (still hidden).
        await UntilAsync(() => editor.View.IsSuspendedAsync(), "the page to be suspended again");

        // A burst while it sleeps: changes that overlap an unanswered doc.applyEdits make the session reload the page
        // from Core (ADR 0122). Either way no edit is lost and page and Core agree.
        for (int i = 0; i < 20; i++)
        {
            hidden.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, $"{i},")]);
        }

        Assert.StartsWith("19,18,17,", hidden.Document.Text, StringComparison.Ordinal);
        Assert.Contains("0,Agent: one", hidden.Document.Text, StringComparison.Ordinal);
        // Polled with doc.getText (render-complete needs a visible page: requestAnimationFrame, ADR 0124).
        string expected = LfText.Of(hidden.Document);
        var sw = Stopwatch.StartNew();
        while (await PageTextOrNullAsync(editor) != expected)
        {
            if (sw.Elapsed > EditorHarness.Timeout) throw new TimeoutException("The page never matched Core after the burst.");
            await Task.Delay(20);
        }

        Assert.True(hidden.IsDirty);

        // Showing it later shows the same text, from the same (resumed) editor.
        shell.Model.ActiveTab = hidden;
        Assert.Same(editor, shell.Service.Find(hidden));
        await RenderedAsync(shell, hidden);
        await PaintedAsync(editor, Stopwatch.GetTimestamp());
        Assert.False(await editor.View.IsSuspendedAsync());
        Assert.Equal(expected, await PageTextAsync(editor));
        Assert.Contains("19,18,17,", string.Join("\n", await RenderedLinesAsync(editor)), StringComparison.Ordinal);
    });

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
    }

    /// <summary>Keeps formatted log messages (bridge diagnostics and host events).</summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages) return [.. _messages];
            }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        private sealed class Logger(RecordingLoggerFactory owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner._messages) owner._messages.Add($"{logLevel}: {formatter(state, exception)}");
            }
        }
    }
}
