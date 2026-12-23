using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Charts follow their data files (folio-dw5, ADR 0310 addendum), against a scripted page and a folder watcher that reports what the test
/// raises: only files the host served (or would serve) are followed, the page can only release them, and the tab's effective watch mode
/// decides whether and when the page is told.
/// </summary>
public sealed class BridgeSessionDataFilesTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly BridgeTestPage _page = new();
    private readonly FakeFolderWatcher _watcher = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeTimeProvider _time = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    private BridgeSession Session => _session!;

    private DocumentTabViewModel Tab => _tab!;

    private string Folder => Path.Combine(_dir.Path, "notes");

    private string Csv => Path.Combine(Folder, "data.csv");

    private string Json => Path.Combine(Folder, "data", "map.json");

    public async ValueTask DisposeAsync()
    {
        await OnUi(() => _session?.Dispose());
        await _page.DisposeAsync();
        _ui.Dispose();
        _dir.Dispose();
    }

    private async Task StartAsync(WatchMode mode = WatchMode.Live, BridgeSessionOptions? options = null)
    {
        Directory.CreateDirectory(Path.Combine(Folder, "data"));
        string path = Path.Combine(Folder, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("# Charts\n"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Csv, "a,b\n1,2\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Json, "[]", TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await OnUi(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs) { WatchMode = mode };
            var commands = new CommandRegistry();
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, commands, "en-US")
            {
                ServedFiles = _watcher,
            };
            _session = new BridgeSession(_tab, context, commands, _dialogs, _ui, NullLogger.Instance, (options ?? new BridgeSessionOptions()) with { TimeProvider = _time });
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
        });
        await ConnectAsync(1);
    }

    private async Task ConnectAsync(int opens)
    {
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open", opens);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private Task OnUi(Action action) => _ui.RunAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private Task<ContentReadDataResult> Read(string url) =>
        _page.RequestAsync(BridgeMessages.ContentReadData, new ContentReadDataPayload { DocId = Session.DocId, Url = url });

    private Task<BridgeException> ReadFails(string url) => Assert.ThrowsAsync<BridgeException>(() => Read(url));

    private async Task Change(params string[] paths)
    {
        await OnUi(() => paths.ToList().ForEach(_watcher.Raise));
        await OnUi(() => { }); // what the watcher reported was posted
    }

    private async Task Pass(int milliseconds)
    {
        _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
        await OnUi(() => { });
    }

    private async Task Uses(params string[] urls)
    {
        await _page.SendEventAsync(BridgeMessages.ContentDataFiles, new ContentDataFilesPayload { DocId = Session.DocId, Urls = urls });
        await RoundTrip();
    }

    /// <summary>A request answered after everything sent before it: what is counted then is all there is.</summary>
    private async Task RoundTrip()
    {
        await ReadFails("refused.exe");
        await OnUi(() => { });
    }

    private async Task<int> Told()
    {
        await RoundTrip();
        return _page.Count("content.dataChanged");
    }

    private string[] Urls => [.. _page.LastEvent(BridgeMessages.ContentDataChanged)!.Urls];

    private async Task<int> Followed()
    {
        int count = 0;
        await OnUi(() => count = Session.FollowedDataFileCount);
        return count;
    }

    [Fact]
    public async Task A_file_a_chart_read_is_followed_and_its_change_is_told_once_in_the_pages_spelling()
    {
        await StartAsync();
        await Read("data.csv");
        await Read("%64ata.csv");
        await Read("data/map.json");
        Assert.Equal(2, await Followed());

        for (int i = 0; i < 5; i++) // written again and again
        {
            await Change(Csv);
            await Pass(100);
        }

        Assert.Equal(0, await Told());
        await Pass(200);
        Assert.Equal(1, await Told());
        Assert.Equal(["data.csv", "%64ata.csv"], Urls);
        Assert.Equal(Session.DocId, _page.LastEvent(BridgeMessages.ContentDataChanged)!.DocId);

        await Pass(5000);
        Assert.Equal(1, await Told());
    }

    [Fact]
    public async Task A_file_that_never_rests_is_told_two_seconds_after_the_first_change()
    {
        await StartAsync();
        await Read("data.csv");
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(0, await Told());
            await Change(Csv);
            await Pass(250);
        }

        Assert.Equal(1, await Told());
    }

    [Fact]
    public async Task Only_what_the_host_served_or_would_serve_is_followed()
    {
        await StartAsync();
        string outside = Path.Combine(_dir.Path, "outside.csv");
        await File.WriteAllTextAsync(outside, "secret", TestContext.Current.CancellationToken);
        await ReadFails("../outside.csv");
        await ReadFails("%2e%2e/outside.csv");
        await ReadFails("../none.csv");
        await ReadFails("doc.md");
        await ReadFails("https://example.com/data.csv");
        await Assert.ThrowsAsync<BridgeException>(() =>
            _page.RequestAsync(BridgeMessages.ContentReadData, new ContentReadDataPayload { DocId = "other", Url = "data.csv" }));
        Assert.Equal(0, await Followed());
        Assert.Empty(_watcher.Active);

        // The page cannot ask for a watch: naming a file only says that it is used.
        await Uses("data.csv", "../outside.csv", "data/map.json");
        Assert.Equal(0, await Followed());
        Assert.Empty(_watcher.Active);

        await Read("data.csv");
        await Uses("data.csv", "data/map.json", "../outside.csv");
        Assert.Equal(1, await Followed());
        await Change(Json, Path.Combine(Folder, "doc.md"), outside);
        await Pass(5000);
        Assert.Equal(0, await Told()); // other files of a watched folder say nothing
    }

    [Fact]
    public async Task A_missing_file_that_appears_and_one_that_is_too_large_are_followed()
    {
        await StartAsync();
        string late = Path.Combine(Folder, "late.csv");
        string big = Path.Combine(Folder, "big.csv");
        using (FileStream stream = File.Create(big))
        {
            stream.SetLength(DocumentDataFiles.MaxFileBytes + 1);
        }

        Assert.Equal(ErrorCode.NotFound, (await ReadFails("late.csv")).Code);
        Assert.Equal(ErrorCode.TooLarge, (await ReadFails("big.csv")).Code);
        await Change(late, big);
        await Pass(300);
        Assert.Equal(1, await Told());
        Assert.Equal(["late.csv", "big.csv"], Urls);
    }

    [Fact]
    public async Task The_file_is_read_after_its_folder_is_watched_but_not_later_than_the_limit()
    {
        await StartAsync();
        var listed = new TaskCompletionSource();
        _watcher.Listed = listed.Task;
        Task<ContentReadDataResult> read = Read("data.csv");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _watcher.Active.Count == 1, "the watch"));
        await File.WriteAllTextAsync(Csv, "new", TestContext.Current.CancellationToken); // before the first listing: the watch cannot tell
        Assert.False(read.IsCompleted);
        listed.SetResult();
        Assert.Equal("new", (await read).Text);

        _watcher.Listed = new TaskCompletionSource().Task; // a place that does not answer
        Task<ContentReadDataResult> slow = Read("data/map.json");
        while (!slow.IsCompleted) // the limit is a timer of the test's clock, started when the read gets there
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await OnUi(() => { });
        }

        Assert.Equal("[]", (await slow).Text);
    }

    [Fact]
    public async Task A_file_no_chart_uses_any_more_is_released()
    {
        await StartAsync();
        await Read("data.csv");
        await Read("data/map.json");
        Assert.Equal(2, _watcher.Active.Count);

        await Uses("data.csv");
        Assert.Equal(1, await Followed());
        Assert.Single(_watcher.Active);

        await _page.SendEventAsync(BridgeMessages.ContentDataFiles, new ContentDataFilesPayload { DocId = "other", Urls = [] });
        await RoundTrip();
        Assert.Equal(1, await Followed());

        await Uses();
        Assert.Empty(_watcher.Active);
    }

    [Fact]
    public async Task A_new_page_load_another_folder_and_closing_release_every_file()
    {
        await StartAsync();
        await Read("data.csv");
        await ConnectAsync(2);
        Assert.Empty(_watcher.Active);

        await Read("data.csv");
        Assert.Single(_watcher.Active);
        string moved = Path.Combine(_dir.Path, "elsewhere", "doc.md");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        _dialogs.SaveAsAnswers.Enqueue(moved);
        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsAsync(TestContext.Current.CancellationToken)));
        await _page.WaitForAsync("content.policy");
        Assert.Empty(_watcher.Active);
        Assert.Equal(ErrorCode.NotFound, (await ReadFails("data.csv")).Code); // now the new folder's
        Assert.Contains("elsewhere", Assert.Single(_watcher.Active).Folder, StringComparison.OrdinalIgnoreCase);

        await OnUi(Session.Dispose);
        Assert.Empty(_watcher.Active);
    }

    [Fact]
    public async Task The_number_of_files_and_folders_is_bounded_and_the_rest_is_still_read()
    {
        await StartAsync(options: new BridgeSessionOptions { MaxDataFiles = 2, MaxDataFolders = 1 });
        await File.WriteAllTextAsync(Path.Combine(Folder, "b.csv"), "b", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Folder, "c.csv"), "c", TestContext.Current.CancellationToken);
        await Read("data.csv");
        Assert.Equal("[]", (await Read("data/map.json")).Text); // a second folder
        await Read("b.csv");
        Assert.Equal("c", (await Read("c.csv")).Text); // a third file
        Assert.Equal(2, await Followed());
        Assert.Single(_watcher.Active);
    }

    [Fact]
    public async Task Monitored_only_says_that_data_is_newer_and_Live_shows_it()
    {
        await StartAsync(WatchMode.Monitored);
        await Read("data.csv");
        await Read("data/map.json");
        await Change(Csv);
        await Pass(5000);
        Assert.Equal(0, await Told());
        Assert.Equal("Monitored: shows when a newer version is on disk. Chart data changed on disk: data.csv. Live shows it", Tab.WatchModeDescription);
        await Change(Json);
        Assert.Contains("2 data files", Tab.WatchModeDescription, StringComparison.Ordinal);
        await Uses("data.csv");
        Assert.Contains("data.csv", Tab.WatchModeDescription, StringComparison.Ordinal);

        await OnUi(() => Tab.WatchMode = WatchMode.Live);
        Assert.Equal(1, await Told());
        Assert.Equal(["data.csv"], Urls);
        Assert.DoesNotContain("data", Tab.WatchModeDescription, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_hold_nothing_is_drawn_and_the_charts_catch_up_when_it_ends()
    {
        await StartAsync();
        await Read("data.csv");
        await Change(Csv); // about to be told
        await OnUi(() => Tab.SetHold(true));
        await Pass(5000);
        Assert.Equal(0, await Told());
        Assert.EndsWith("Chart data changed on disk: data.csv. Resume updates shows it", Tab.WatchModeDescription, StringComparison.Ordinal);

        await OnUi(() => Tab.SetHold(false));
        Assert.Equal(1, await Told());
        Assert.Equal(["data.csv"], Urls);
        await Pass(5000);
        Assert.Equal(1, await Told());
    }

    [Fact]
    public async Task On_hold_loading_the_documents_newest_version_shows_the_waiting_data_too()
    {
        await StartAsync();
        await Read("data.csv");
        await OnUi(() => Tab.SetHold(true));
        await Change(Csv);
        await File.WriteAllTextAsync(Path.Combine(Folder, "doc.md"), "# Newer\n", TestContext.Current.CancellationToken);
        DocumentLoadResult newer = await DocumentFile.LoadAsync(Path.Combine(Folder, "doc.md"), cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() => Session.ApplyReloadAsync(newer.Document!, TestContext.Current.CancellationToken));
        Assert.Equal(1, await Told());
    }

    [Fact]
    public async Task Static_watches_nothing_and_back_in_Live_every_chart_reads_again()
    {
        await StartAsync();
        await Read("data.csv");
        await OnUi(() => Tab.WatchMode = WatchMode.Static);
        Assert.Empty(_watcher.Active);
        await Read("data/map.json");
        Assert.Empty(_watcher.Active);
        await OnUi(() => _watcher.RaiseOnAll(Csv));
        await Pass(5000);
        Assert.Equal(0, await Told());
        Assert.Equal("Static: not watching for changes", Tab.WatchModeDescription);

        await OnUi(() => Tab.WatchMode = WatchMode.Live);
        Assert.Equal(2, _watcher.Active.Count);
        Assert.Equal(1, await Told());
        Assert.Equal(["data.csv", "data/map.json"], Urls.Order(StringComparer.Ordinal));
    }
}
