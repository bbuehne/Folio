using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using CoreThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The host end of the lasting change marks (folio-d64.2.2, ADR 0834): the <c>editor.changeMarks</c> setting reaches the page in
/// <c>bridge.hello</c> and on change, and the page's <c>changeMarks.count</c> becomes the tab's status bar count.
/// </summary>
public sealed class ChangeMarksHostTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private EditorHostContext? _context;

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

    private async Task StartAsync(FolioSettings? settings = null)
    {
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("a\n\nb\n"), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            _context = new EditorHostContext(
                new ThemeInfo { Mode = CoreThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, _commands, "en-US");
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

    private Task Count(string docId, long count) =>
        _page.SendEventAsync(BridgeMessages.ChangeMarksCount, new ChangeMarksCountPayload { DocId = docId, Count = count });

    [Fact]
    public void The_setting_fills_the_page_settings_and_the_default_is_until_the_next_write()
    {
        Assert.Equal(ChangeMarksMode.UntilNextWrite, EditorHostContext.MapSettings(FolioSettings.Defaults).ChangeMarks);
        foreach (ChangeMarksMode mode in Enum.GetValues<ChangeMarksMode>())
        {
            FolioSettings s = FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { ChangeMarks = mode } };
            Assert.Equal(mode, EditorHostContext.MapSettings(s).ChangeMarks);
        }
    }

    [Fact]
    public async Task The_setting_reaches_the_page_in_hello_and_on_change()
    {
        FolioSettings untilCleared = FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { ChangeMarks = ChangeMarksMode.UntilCleared } };
        await StartAsync(untilCleared);
        Assert.Equal(ChangeMarksMode.UntilCleared, _context!.CreateHelloResult().Settings.ChangeMarks);

        await _ui.RunAsync(() =>
        {
            _context.UpdateSettings(FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { ChangeMarks = ChangeMarksMode.Fade } });
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("settings.changed");
        Assert.Equal(ChangeMarksMode.Fade, _page.LastEvent(BridgeMessages.SettingsChanged)!.ChangeMarks);
    }

    [Fact]
    public async Task The_pages_count_becomes_the_tabs_status_and_hides_at_zero()
    {
        await StartAsync();
        await _ui.RunAsync(() =>
        {
            Assert.Equal(0, _tab!.ChangeMarkCount);
            Assert.Equal(string.Empty, _tab.ChangeMarksDisplay);
            return Task.CompletedTask;
        });

        await Count(Session.DocId, 2);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.ChangeMarkCount == 2, "the count"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal("2 changes", _tab!.ChangeMarksDisplay);
            Assert.Equal("Changes from outside Folio: 2", _tab.ChangeMarksAccessibleName);
            return Task.CompletedTask;
        });

        await Count(Session.DocId, 1);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.ChangeMarkCount == 1, "the count"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal("1 change", _tab!.ChangeMarksDisplay);
            return Task.CompletedTask;
        });

        await Count(Session.DocId, 0);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.ChangeMarkCount == 0, "the count to reset"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(string.Empty, _tab!.ChangeMarksDisplay);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task The_pages_report_of_the_user_s_input_reaches_the_tab_and_one_for_another_document_does_not()
    {
        await StartAsync();
        int active = 0;
        await _ui.RunAsync(() =>
        {
            _tab!.UserActive += (_, _) => active++;
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.ViewUserActive, new ViewUserActivePayload { DocId = "another" });
        await _page.SendEventAsync(BridgeMessages.ViewUserActive, new ViewUserActivePayload { DocId = Session.DocId });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => active == 1, "the user activity"));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            Assert.Equal(1, active);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_count_for_another_document_is_ignored()
    {
        await StartAsync();
        await Count("someone-else", 5);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            Assert.Equal(0, _tab!.ChangeMarkCount);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task The_flash_only_mode_shows_no_count_and_the_count_returns_when_the_mode_does()
    {
        await StartAsync();
        await Count(Session.DocId, 3);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.ChangeMarkCount == 3, "the count"));

        await _ui.RunAsync(() =>
        {
            _context!.UpdateSettings(FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { ChangeMarks = ChangeMarksMode.Fade } });
            Assert.Equal(0, _tab!.ChangeMarkCount);
            return Task.CompletedTask;
        });
        await _ui.RunAsync(() =>
        {
            _context!.UpdateSettings(FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { ChangeMarks = ChangeMarksMode.UntilCleared } });
            Assert.Equal(3, _tab!.ChangeMarkCount);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Releasing_the_page_resets_the_count()
    {
        await StartAsync();
        await Count(Session.DocId, 4);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.ChangeMarkCount == 4, "the count"));

        await _ui.RunAsync(() =>
        {
            Session.Dispose();
            Assert.Equal(0, _tab!.ChangeMarkCount);
            return Task.CompletedTask;
        });
    }
}
