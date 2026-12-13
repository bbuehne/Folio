using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Region cycling between the host and the editor page (folio-1nw, ADR 0821): <c>view.regions</c> asks which page regions
/// are shown and focused, <c>view.focusRegion</c> gives one the keyboard.
/// </summary>
public sealed class BridgeSessionFocusTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    private BridgeSession Session => _session!;

    public async ValueTask DisposeAsync()
    {
        await _ui.RunAsync(() =>
        {
            _session?.Dispose();
            return Task.CompletedTask;
        });
        await _page.DisposeAsync();
        _ui.Dispose();
        _dir.Dispose();
    }

    private async Task StartAsync(bool open = true)
    {
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("# a\n\nb\n"), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            if (open) _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        if (!open) return;
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private async Task<T> OnUi<T>(Func<Task<T>> body)
    {
        T value = default!;
        await _ui.RunAsync(async () => value = await body());
        return value;
    }

    [Fact]
    public async Task The_page_says_which_regions_it_shows_and_which_one_has_the_keyboard()
    {
        await StartAsync();
        _page.Regions = new ViewRegionsResult { Regions = [PageRegion.Outline, PageRegion.Editor, PageRegion.Preview, PageRegion.Editor], Focused = PageRegion.Preview };

        PageRegionsAnswer? answer = await OnUi(() => _tab!.GetPageRegionsAsync(TestContext.Current.CancellationToken));

        Assert.NotNull(answer);
        Assert.Equal([FocusRegion.Outline, FocusRegion.Editor, FocusRegion.Preview], answer.Regions); // each once; Visible orders them
        Assert.Equal(FocusRegion.Preview, answer.Focused);
        Envelope asked = Assert.Single(_page.Received, e => e.Type == "view.regions");
        Assert.Equal(Session.DocId, System.Text.Json.JsonSerializer.Deserialize(asked.Payload!.Value, BridgeJsonContext.Default.ViewRegionsPayload)!.DocId);
    }

    [Fact]
    public async Task A_page_that_refuses_gives_no_answer_and_the_caller_falls_back()
    {
        await StartAsync();
        _page.RegionsError = new BridgeError { Code = ErrorCode.NotFound, Message = "no such document" };
        Assert.Null(await OnUi(() => _tab!.GetPageRegionsAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task No_document_open_in_the_page_means_no_answer_and_nothing_sent()
    {
        await StartAsync(open: false);
        Assert.Null(await OnUi(() => _tab!.GetPageRegionsAsync(TestContext.Current.CancellationToken)));
        Assert.False(await OnUi(() => Task.FromResult(_tab!.FocusPageRegion(FocusRegion.Editor))));
        Assert.Equal(0, _page.Count("view.regions"));
        Assert.Equal(0, _page.Count("view.focusRegion"));
    }

    [Fact]
    public async Task Focusing_a_page_region_sends_view_focus_region_and_a_shell_region_sends_nothing()
    {
        await StartAsync();
        Assert.True(await OnUi(() => Task.FromResult(_tab!.FocusPageRegion(FocusRegion.Outline))));
        await _page.WaitForAsync("view.focusRegion");
        ViewFocusRegionPayload sent = _page.LastEvent(BridgeMessages.ViewFocusRegion)!;
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal(PageRegion.Outline, sent.Region);

        Assert.False(await OnUi(() => Task.FromResult(_tab!.FocusPageRegion(FocusRegion.TabStrip))));
        Assert.Equal(1, _page.Count("view.focusRegion"));
    }

    [Fact]
    public async Task A_tab_without_a_page_has_no_answer()
    {
        string path = Path.Combine(_dir.Path, "loose.md");
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs);
        Assert.Null(await tab.GetPageRegionsAsync(TestContext.Current.CancellationToken));
        Assert.False(tab.FocusPageRegion(FocusRegion.Editor));
    }
}
