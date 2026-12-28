using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The pre-warmed spare editor (ADR 0018 as amended by folio-72m.27): created when idle after an editor rendered,
/// collapsed and without a document; the next tab shown in its window takes it over; it counts against the live-editor
/// cap, and goes away when the cap is reached, under memory pressure, with its window, or when theme or settings change.
/// Real WebView2 in off-screen, never-activated windows. No timing is asserted.
/// </summary>
public sealed class SpareEditorTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TestAppViewModel _app = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-spare-tests", Guid.NewGuid().ToString("N"));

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

    private sealed record Shell(Window Window, WindowViewModel Model, WindowEditorHost Host, EditorHostService Service, TextBox Field) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Service.DisposeAsync();
            Window.Close();
        }
    }

    private EditorHostService CreateService(
        EditorHostContext context, int maxLiveEditors = EditorHostOptions.DefaultMaxLiveEditors, Func<bool>? isMemoryLow = null, bool prewarmSpare = true) =>
        new(_env.Environment, context, _app.App.Commands, new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), NullLoggerFactory.Instance,
            new EditorHostOptions
            {
                MaxLiveEditors = maxLiveEditors,
                PrewarmSpare = prewarmSpare,
                IsMemoryLow = isMemoryLow ?? (() => false),
                SpareMemoryCheckInterval = TimeSpan.FromMilliseconds(100),
            });

    private EditorHostContext CreateContext() => new(
        new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _app.App.Commands, "en-US");

    /// <summary>A window with a text field above the editor panel; the field holds the window's logical focus.</summary>
    private async Task<Shell> StartAsync(EditorHostService service)
    {
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        var field = new TextBox { Text = "focus stays here" };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(panel, 1);
        grid.Children.Add(field);
        grid.Children.Add(panel);
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio spare editor test",
            Width = 900,
            Height = 700,
            WindowStyle = WindowStyle.None,
            Content = grid,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        host.AttachPanel(panel);
        FocusManager.SetFocusedElement(window, field);
        return new Shell(window, model, host, service, field);
    }

    private string WriteFile(string name, string text)
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private async Task<DocumentTabViewModel> OpenAsync(Shell shell, string name, string text)
    {
        await shell.Model.OpenDocumentAsync(WriteFile(name, text), TestContext.Current.CancellationToken);
        return shell.Model.ActiveTab!;
    }

    private static async Task<TabEditor> RenderedAsync(Shell shell, DocumentTabViewModel tab)
    {
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        using var timeout = new CancellationTokenSource(EditorHarness.Timeout);
        await editor.WaitForRenderCompleteAsync(timeout.Token);
        return editor;
    }

    /// <summary>Waits until the service holds a spare whose page has handshaken.</summary>
    private static async Task<EditorWebView> ReadySpareAsync(EditorHostService service, EditorWebView? notThis = null)
    {
        await UntilAsync(() => service.Spare is { Endpoint.IsReady: true } s && !ReferenceEquals(s, notThis), "a handshaken spare editor");
        return service.Spare!;
    }

    /// <summary>Lets every queued dispatcher operation down to ApplicationIdle run (spare creation is scheduled there).</summary>
    private Task IdleAsync() => ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle).Task;

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > EditorHarness.Timeout) throw new TimeoutException("Timed out waiting for " + what);
            await Task.Delay(10);
        }
    }

    private static async Task<string> PageTextAsync(TabEditor editor)
    {
        DocGetTextResult result = await Task.Run(() => editor.View.Endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = editor.Session.DocId }));
        return LfText.Normalize(result.Content);
    }

    private static IntPtr WebViewHandle(EditorWebView view) => ((HwndHost)view.Child).Handle;

    private static DependencyObject? VisualParentOf(EditorWebView view) => System.Windows.Media.VisualTreeHelper.GetParent(view);

    [Fact]
    public Task The_next_tab_takes_over_the_spare_and_a_new_spare_follows() => ui.RunAsync(async () =>
    {
        EditorHostContext context = CreateContext();
        await using Shell shell = await StartAsync(CreateService(context));
        DocumentTabViewModel a = await OpenAsync(shell, "a.md", "# A\r\n");
        TabEditor editorA = await RenderedAsync(shell, a);
        Assert.Equal(0, shell.Service.SpareCounts.Adopted);

        EditorWebView spare = await ReadySpareAsync(shell.Service);
        Assert.Same(shell.Host, shell.Service.SpareHost);
        Assert.False(spare.HasDocument);
        Assert.DoesNotContain(shell.Host.Editors, e => ReferenceEquals(e.View, spare));
        Assert.Single(shell.Service.LiveEditors);

        // The next tab's editor is the spare: same WebView, now with the tab's document, shown and rendered.
        DocumentTabViewModel b = await OpenAsync(shell, "b.md", "# B\r\n\r\nFrom the spare.\r\n");
        TabEditor editorB = await RenderedAsync(shell, b);
        Assert.Same(spare, editorB.View);
        Assert.True(spare.HasDocument);
        Assert.True(editorB.IsShown);
        Assert.Equal("# B\n\nFrom the spare.\n", await PageTextAsync(editorB));
        Assert.Equal(1, shell.Service.SpareCounts.Adopted);
        Assert.Equal(2, shell.Service.LiveEditors.Count);

        // The first tab's editor is untouched.
        Assert.Equal("# A\n", await PageTextAsync(editorA));
        Assert.Same(shell.Host, editorB.Owner);

        // A new spare follows, and the third tab takes that one.
        EditorWebView next = await ReadySpareAsync(shell.Service, notThis: spare);
        DocumentTabViewModel c = await OpenAsync(shell, "c.md", "# C\r\n");
        TabEditor editorC = await RenderedAsync(shell, c);
        Assert.Same(next, editorC.View);
        Assert.Equal("# C\n", await PageTextAsync(editorC));
        Assert.Equal(2, shell.Service.SpareCounts.Adopted);
    });

    /// <summary>
    /// What is typed while a tab opens is kept in a text box and entered in that tab, in order (ADR 0885, folio-uli7): in the first tab,
    /// whose page has to start, in one that takes the spare, and in one that is hidden again before its page has the document.
    /// </summary>
    [Fact]
    public Task Text_typed_while_a_tab_opens_goes_into_that_tab() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync(CreateService(CreateContext()));
        TabEditor first = TypeWhileOpening(await OpenAsync(shell, "a.md", "A"), "one\r\n\ttwo ");
        await HandedOverAsync(first);
        Assert.Matches("^one\n(\t| +)two A$", await PageTextAsync(first));
        Assert.True(first.Tab.IsDirty);

        await ReadySpareAsync(shell.Service);
        TabEditor second = TypeWhileOpening(await OpenAsync(shell, "b.md", "B"), "in b ");
        TabEditor third = TypeWhileOpening(await OpenAsync(shell, "c.md", "C"), "in c "); // hides b, which is still opening
        await HandedOverAsync(second);
        await HandedOverAsync(third);
        await UntilAsync(() => !((Grid)third.View.Parent).Children.OfType<EarlyKeysBox>().Any(), "the text boxes to go");
        Assert.Equal("in b B", await PageTextAsync(second));
        Assert.Equal("in c C", await PageTextAsync(third));
        Assert.Matches("^one\n(\t| +)two A$", await PageTextAsync(first));
        Assert.False(TestWindows.ForegroundIsOurs());

        TabEditor TypeWhileOpening(DocumentTabViewModel tab, string text)
        {
            TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
            EarlyKeysBox box = editor.EarlyKeys ?? throw new InvalidOperationException("The page had its document before the test could type.");
            Assert.Null(editor.KeyboardStandIn); // a file opens rendered, where nobody types
            tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
            Assert.True(box.IsVisible);
            Assert.Same(box, editor.KeyboardStandIn);
            box.AppendText(text);
            return editor;
        }

        async Task HandedOverAsync(TabEditor editor)
        {
            await UntilAsync(() => editor.EarlyKeys is null, "the page to take the text");
            Assert.Null(editor.KeyboardStandIn);
        }
    });

    /// <summary>
    /// Between Enter in Go to File and the tab of the chosen file, the window keeps what is typed (ADR 0887): it goes into that file, whether
    /// its page still opens, is open in another tab or was the active one all along, and nowhere when the file does not come.
    /// </summary>
    [Fact]
    public Task Text_typed_behind_a_choice_in_Go_to_File_goes_into_that_file_only() => ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync(CreateService(CreateContext()));
        DocumentTabViewModel a = await OpenAsync(shell, "a.md", "A");
        a.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        TabEditor first = await RenderedAsync(shell, a);
        await UntilAsync(() => first.EarlyKeys is null, "the first page to have the keyboard");
        var panel = (Grid)first.View.Parent;
        int Boxes() => panel.Children.OfType<EarlyKeysBox>().Count(b => b.IsVisible);

        // The active file itself: its page takes the text.
        shell.Host.WaitForFile(a.FilePath!);
        Assert.Equal(1, Boxes());
        Assert.Same(shell.Host.Keyboard.StandIn(), panel.Children.OfType<EarlyKeysBox>().Single());
        shell.Host.Keyboard.StandIn()!.AppendText("in a ");
        await shell.Host.EndWaitingAsync();
        Assert.Equal("in a A", await PageTextAsync(first));
        Assert.Equal(0, Boxes());

        // A file that never comes: the text is not put into the document that is still shown.
        shell.Host.WaitForFile(a.FilePath + ".missing");
        shell.Host.Keyboard.StandIn()!.AppendText("nowhere");
        await shell.Host.EndWaitingAsync();
        Assert.Null(shell.Host.Keyboard.StandIn());
        Assert.Equal("in a A", await PageTextAsync(first));

        // A file that opens in raw view while the text waits.
        DocumentTabViewModel b = await OpenAsync(shell, "b.md", "B");
        b.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        TabEditor second = await RenderedAsync(shell, b);
        await UntilAsync(() => second.EarlyKeys is null, "the second page to have the keyboard");
        shell.Host.WaitForFile(a.FilePath!);
        shell.Host.Keyboard.StandIn()!.AppendText("again ");
        shell.Host.Model.ActiveTab = a;
        await shell.Host.EndWaitingAsync();
        Assert.Equal("again A", (await PageTextAsync(first)).Replace("in a ", "", StringComparison.Ordinal));
        Assert.Equal("B", await PageTextAsync(second));
        Assert.Equal(0, Boxes());
        Assert.False(TestWindows.ForegroundIsOurs());
    });

    /// <summary>What the page held goes in front of the keys that reached the box first, and Backspace takes back held text only.</summary>
    [Fact]
    public Task Held_typing_goes_in_front_of_what_was_typed_in_the_box() => ui.RunAsync(() =>
    {
        var box = new TextBox { AcceptsReturn = true, Text = "lo", CaretIndex = 2 };
        foreach (string key in new[] { "\b", "H", "x", "\b", "e", "l" }) HeldTyping.Put(box, key);
        Assert.Equal("Hello", box.Text);
        Assert.Equal(5, box.CaretIndex);

        box.Clear();
        HeldTyping.Reset(box);
        box.Text = "2";
        HeldTyping.Put(box, "1\n");
        Assert.Equal("1\n2", box.Text);

        var query = new TextBox();
        foreach (string key in new[] { "a", "\n", "\t", "b" }) HeldTyping.Put(query, key);
        Assert.Equal("ab", query.Text);
        return Task.CompletedTask;
    });

    /// <summary>Keys that were saved when the box lost the keyboard (ADR 0904) are entered where the caret is, as typing them would.</summary>
    [Fact]
    public Task Saved_keys_are_entered_at_the_caret() => ui.RunAsync(() =>
    {
        var box = new EarlyKeysBox { Text = "ad", CaretIndex = 1 };
        box.Enter("bx\bc");
        Assert.Equal("abcd", box.Text);
        Assert.Equal(3, box.CaretIndex);
        box.Enter("\n\t");
        Assert.Equal("abc" + Environment.NewLine + "\td", box.Text);

        var empty = new EarlyKeysBox();
        empty.Enter("\ba");
        Assert.Equal("a", empty.Text);
        return Task.CompletedTask;
    });

    /// <summary>
    /// Measurement through the shell's own path (view model open, <see cref="WindowEditorHost"/>, session render-complete),
    /// with and without the spare. Written to the test output only: timing depends on the machine.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Tab_open_to_render_complete_through_the_shell(bool prewarmSpare) => ui.RunAsync(async () =>
    {
        EditorHostContext context = CreateContext();
        await using Shell shell = await StartAsync(CreateService(context, prewarmSpare: prewarmSpare));
        string oneMb = string.Concat(Enumerable.Repeat("A line of Markdown text with some words in it, Ünïcödé 漢字.\r\n", 16_000));
        await RenderedAsync(shell, await OpenAsync(shell, "first.md", "# First\r\n"));
        var times = new List<(string Size, double Ms)>();
        for (int i = 0; i < 3; i++)
        {
            foreach ((string size, string text) in new[] { ("small", "# Small\r\n"), ("1 MB", oneMb) })
            {
                // As after a pause in real use: the spare (if on) is ready, and the machine has settled.
                if (prewarmSpare) await ReadySpareAsync(shell.Service);
                await Task.Delay(1000);
                long t0 = Stopwatch.GetTimestamp();
                DocumentTabViewModel tab = await OpenAsync(shell, $"{size.Replace(' ', '_')}{i}.md", text);
                TabEditor editor = await RenderedAsync(shell, tab);
                times.Add((size, Stopwatch.GetElapsedTime(t0).TotalMilliseconds));
                Assert.Equal(prewarmSpare, shell.Service.SpareCounts.Adopted > 0);
                Assert.True(editor.IsShown);
            }
        }

        foreach (IGrouping<string, (string Size, double Ms)> g in times.GroupBy(t => t.Size))
        {
            double[] ms = [.. g.Select(t => t.Ms).Order()];
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"spare {(prewarmSpare ? "on" : "off")}, {g.Key}: open (file read + tab + editor) to render-complete median {ms[ms.Length / 2]:0} ms, max {ms[^1]:0} ms ({string.Join(", ", ms.Select(m => m.ToString("0")))})");
        }
    });

    [Fact]
    public Task The_spare_is_never_shown_and_never_takes_focus() => ui.RunAsync(async () =>
    {
        EditorHostContext context = CreateContext();
        await using Shell shell = await StartAsync(CreateService(context));
        DocumentTabViewModel a = await OpenAsync(shell, "a.md", "# A\r\n");
        TabEditor editorA = await RenderedAsync(shell, a);
        EditorWebView spare = await ReadySpareAsync(shell.Service);

        // Shown editor for comparison: its WebView2 window is visible, so the check below is meaningful.
        Assert.True(TestWindows.IsShown(WebViewHandle(editorA.View)));

        Assert.Equal(Visibility.Collapsed, spare.Visibility);
        Assert.False(spare.IsVisible);
        Assert.False(TestWindows.IsShown(WebViewHandle(spare)), "The spare's WebView2 window is visible.");
        Assert.False(spare.IsKeyboardFocusWithin);
        Assert.Same(shell.Field, FocusManager.GetFocusedElement(shell.Window));
        Assert.False(TestWindows.ForegroundIsOurs(), "Creating the spare made a test window the foreground window.");
        Assert.DoesNotContain(spare, Automation.AutomationSurfaces.VisibleIn(shell.Window).Select(s => s.Element));
    });

    [Fact]
    public Task The_spare_counts_against_the_cap_and_is_disposed_when_another_window_reaches_it() => ui.RunAsync(async () =>
    {
        EditorHostContext context = CreateContext();
        EditorHostService service = CreateService(context, maxLiveEditors: 3);
        await using Shell first = await StartAsync(service);
        await using Shell second = await StartAsync(service);

        DocumentTabViewModel a = await OpenAsync(first, "a.md", "a\r\n");
        await RenderedAsync(first, a);
        EditorWebView s1 = await ReadySpareAsync(service);
        DocumentTabViewModel b = await OpenAsync(first, "b.md", "b\r\n");
        Assert.Same(s1, (await RenderedAsync(first, b)).View);

        // Two live editors and a spare: three WebViews, the cap.
        EditorWebView s2 = await ReadySpareAsync(service, notThis: s1);
        Assert.Same(first.Host, service.SpareHost);
        Assert.Equal(2, service.LiveEditors.Count);

        // A tab in the other window gets a new WebView (the spare stays in its own window); that is the third live
        // editor, so the spare goes and no new one is made.
        DocumentTabViewModel c = await OpenAsync(second, "c.md", "c\r\n");
        TabEditor editorC = await RenderedAsync(second, c);
        Assert.NotSame(s2, editorC.View);
        Assert.Null(service.Spare);
        await UntilAsync(() => !s2.HasWebView, "the spare's WebView2 to be disposed");
        Assert.Equal(3, service.LiveEditors.Count);
        await IdleAsync();
        Assert.Null(service.Spare);
        Assert.Equal(2, service.SpareCounts.Created);
        Assert.Null(first.Host.Spare);
        Assert.Null(VisualParentOf(s2));
    });

    [Fact]
    public Task The_spare_goes_under_memory_pressure_on_a_theme_change_and_with_its_window() => ui.RunAsync(async () =>
    {
        bool low = false;
        EditorHostContext context = CreateContext();
        await using Shell shell = await StartAsync(CreateService(context, isMemoryLow: () => Volatile.Read(ref low)));
        DocumentTabViewModel a = await OpenAsync(shell, "a.md", "a\r\n");
        await RenderedAsync(shell, a);
        EditorWebView s1 = await ReadySpareAsync(shell.Service);

        // Memory pressure: disposed at the next check, and none is made while it lasts.
        Volatile.Write(ref low, true);
        await UntilAsync(() => shell.Service.Spare is null, "the spare to be disposed under memory pressure");
        await UntilAsync(() => !s1.HasWebView, "the spare's WebView2 to be disposed");
        DocumentTabViewModel b = await OpenAsync(shell, "b.md", "b\r\n");
        TabEditor editorB = await RenderedAsync(shell, b);
        Assert.NotSame(s1, editorB.View);
        await IdleAsync();
        Assert.Null(shell.Service.Spare);

        // Pressure over: the next rendered tab brings a spare back.
        Volatile.Write(ref low, false);
        DocumentTabViewModel c = await OpenAsync(shell, "c.md", "c\r\n");
        await RenderedAsync(shell, c);
        EditorWebView s2 = await ReadySpareAsync(shell.Service);

        // A theme change: the spare's handshake carried the old theme, so it is replaced by a new one.
        context.UpdateTheme(new ThemeInfo { Mode = ThemeMode.Dark, Accent = "#0078d4", ReducedMotion = false });
        EditorWebView s3 = await ReadySpareAsync(shell.Service, notThis: s2);
        await UntilAsync(() => !s2.HasWebView, "the replaced spare's WebView2 to be disposed");
        DocumentTabViewModel d = await OpenAsync(shell, "d.md", "d\r\n");
        TabEditor editorD = await RenderedAsync(shell, d);
        Assert.Same(s3, editorD.View);

        // The window closes: its spare goes with it.
        EditorWebView s4 = await ReadySpareAsync(shell.Service, notThis: s3);
        shell.Host.Dispose();
        Assert.Null(shell.Service.Spare);
        await UntilAsync(() => !s4.HasWebView, "the closed window's spare to be disposed");
    });
}
