using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The tab's content zoom between the host and the editor page (folio-4x5.16, ADR 0734): <c>doc.open</c> carries it,
/// <c>view.state</c> reports the page's own zoom changes, <c>view.setZoom</c> sends the host's.
/// </summary>
public sealed class BridgeSessionZoomTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private EditorHostContext? _context;

    private DocumentTabViewModel Tab => _tab!;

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

    private async Task StartAsync(Action<DocumentTabViewModel>? configure = null, double settingZoom = 1.0)
    {
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("# a\n\nb\n"), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        FolioSettings settings = FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { Zoom = settingZoom } };
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs) { DefaultZoom = settingZoom };
            configure?.Invoke(_tab);
            _context = new EditorHostContext(new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings, _commands, "en-US");
            _session = new BridgeSession(_tab, _context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private static EditorViewState PageState(double zoom)
    {
        var caret = new Position { Line = 1, Column = 1 };
        return new EditorViewState
        {
            Cursor = caret,
            Selections = [new Selection { Anchor = caret, Active = caret }],
            FirstVisibleLine = 1,
            ScrollTop = 0,
            Zoom = zoom,
            ViewMode = ViewMode.Rendered,
        };
    }

    private Task OnUi(Action action) => _ui.RunAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Doc_open_carries_the_zoom_setting_for_a_tab_that_follows_it()
    {
        await StartAsync(settingZoom: 1.5);
        Assert.Equal(1.5, Assert.Single(_page.OpenPayloads).ViewState!.Zoom);
    }

    [Fact]
    public async Task Hello_settings_carry_the_zoom_setting_as_the_default()
    {
        await StartAsync(settingZoom: 1.25);
        HelloResult hello = await _page.ConnectAsync();
        Assert.Equal(1.25, hello.Settings.DefaultZoom);
        Assert.Equal(1.0, hello.Settings.InterfaceScale);
    }

    [Fact]
    public async Task Doc_open_carries_the_tabs_own_zoom_over_the_zoom_the_page_last_reported()
    {
        await StartAsync(tab => tab.SetContentZoom(2));
        Assert.Equal(2, Assert.Single(_page.OpenPayloads).ViewState!.Zoom);
    }

    [Fact]
    public async Task A_zoom_command_sends_view_set_zoom_and_the_page_report_does_not_echo_back()
    {
        await StartAsync();
        await OnUi(() => Tab.ZoomIn());
        await _page.WaitForAsync("view.setZoom");
        ViewSetZoomPayload sent = _page.LastEvent(BridgeMessages.ViewSetZoom)!;
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal(1.1, sent.Zoom);

        // The page applies it and reports it in its next view.state: nothing is sent back.
        await _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload { DocId = Session.DocId, State = PageState(1.1) });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.ViewState.CaretLine == 1, "the view state"));
        await OnUi(() => Assert.Equal(1.1, Tab.ContentZoom));
        Assert.Equal(1, _page.Count("view.setZoom"));
    }

    [Fact]
    public async Task The_pages_own_zoom_becomes_the_tabs_zoom()
    {
        await StartAsync(settingZoom: 1.25);
        await _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload { DocId = Session.DocId, State = PageState(1.75) });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.EffectiveZoom == 1.75, "the tab to take the page's zoom"));
        await OnUi(() => Assert.Equal(1.75, Tab.ContentZoom));

        // Ctrl+0 in the page resets to the setting (defaultZoom): the tab follows the setting again.
        await _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload { DocId = Session.DocId, State = PageState(1.25) });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.ContentZoom is null, "the tab to follow the setting"));
        Assert.Equal(0, _page.Count("view.setZoom"));
    }

    [Fact]
    public async Task A_new_zoom_setting_reaches_the_page_of_a_tab_that_follows_it()
    {
        await StartAsync();
        await OnUi(() => Tab.DefaultZoom = 2);
        await _page.WaitForAsync("view.setZoom");
        Assert.Equal(2, _page.LastEvent(BridgeMessages.ViewSetZoom)!.Zoom);
    }

    [Fact]
    public async Task A_reloaded_page_opens_at_the_tabs_zoom()
    {
        await StartAsync();
        await OnUi(() => Tab.SetContentZoom(3));
        await _page.WaitForAsync("view.setZoom");
        Assert.Equal(3, _page.LastEvent(BridgeMessages.ViewSetZoom)!.Zoom);

        await _page.ConnectAsync(); // the page reloads (a crash or a new page): its doc.open carries the zoom
        await _page.WaitForAsync("doc.open", 2);
        Assert.Equal(3, _page.OpenPayloads.Last().ViewState!.Zoom);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open again"));
        Assert.Equal(1, _page.Count("view.setZoom")); // the open carried it: nothing more to send
    }
}
