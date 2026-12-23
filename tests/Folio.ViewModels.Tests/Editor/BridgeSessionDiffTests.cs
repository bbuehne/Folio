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
/// The host end of the diff view (folio-e33.6, ADR 0350): <see cref="BridgeSession.OpenDiffAsync"/> and
/// <see cref="BridgeSession.CloseDiff"/> against a scripted page over a real <see cref="BridgeEndpoint"/>, and the
/// <c>diff.state</c> events that keep <see cref="BridgeSession.IsDiffOpen"/> and <see cref="BridgeSession.DiffHunkCount"/> current.
/// No command or banner calls this yet (folio-e33.5, folio-e33.7).
/// </summary>
public sealed class BridgeSessionDiffTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly List<DiffStateChangedEventArgs> _states = [];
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

    private async Task StartAsync(string text, bool connect = true)
    {
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _session.DiffStateChanged += (_, e) => _states.Add(e);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        if (!connect) return;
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

    private Task<T> OnUi<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _ui.RunAsync(async () =>
        {
            try
            {
                done.SetResult(await work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    [Fact]
    public async Task Opening_the_diff_sends_the_disk_text_and_label_for_this_document_and_marks_it_open()
    {
        await StartAsync("# Title\nbody\n");

        bool opened = await OnUi(() => Session.OpenDiffAsync("# Title\nrewritten\n", "On disk, changed 14:03"));

        Assert.True(opened);
        DiffOpenPayload sent = Assert.Single(_page.DiffOpens);
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal("# Title\nrewritten\n", sent.DiskText);
        Assert.Equal("On disk, changed 14:03", sent.DiskLabel);
        await _ui.RunAsync(() =>
        {
            Assert.True(Session.IsDiffOpen);
            return Task.CompletedTask;
        });
        Assert.Contains(_states, s => s.IsOpen);
    }

    [Fact]
    public async Task The_disk_text_keeps_its_line_terminators_exactly()
    {
        await StartAsync("a\r\nb\r\n");
        const string disk = "a\r\nB\rc\nd\r\n";

        Assert.True(await OnUi(() => Session.OpenDiffAsync(disk)));

        DiffOpenPayload sent = Assert.Single(_page.DiffOpens);
        Assert.Equal(disk, sent.DiskText);
        Assert.Null(sent.DiskLabel);
    }

    [Fact]
    public async Task A_large_disk_text_travels_in_chunks_and_arrives_whole()
    {
        await StartAsync("start\n");
        string disk = string.Concat(Enumerable.Range(0, 120_000).Select(i => $"line {i} of the generated document\n"));
        Assert.True(disk.Length > 2 * ProtocolConstants.ChunkChars);

        Assert.True(await OnUi(() => Session.OpenDiffAsync(disk)));

        Assert.True(_page.ChunkEvents >= 2, "the text should not have gone as one message");
        Assert.Equal(disk, Assert.Single(_page.DiffOpens).DiskText);
    }

    [Fact]
    public async Task The_page_reports_the_hunk_count_and_the_session_follows_it()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenDiffAsync("a\nc\n"));

        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = true, HunkCount = 3 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.DiffHunkCount == 3, "the hunk count"));
        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = true, HunkCount = 2 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.DiffHunkCount == 2, "the hunk count"));

        Assert.Equal([3, 2], _states.Where(s => s.IsOpen && s.HunkCount > 0).Select(s => s.HunkCount));
    }

    [Fact]
    public async Task The_user_closing_the_view_clears_the_state_and_says_why()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenDiffAsync("a\nc\n"));
        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = true, HunkCount = 1 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.DiffHunkCount == 1, "the hunk count"));

        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = false, HunkCount = 0, CloseReason = DiffCloseReason.User });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => !Session.IsDiffOpen, "the view to close"));

        Assert.Equal(DiffCloseReason.User, _states[^1].CloseReason);
        Assert.False(_states[^1].IsOpen);
        await _ui.RunAsync(() =>
        {
            Assert.Equal(0, Session.DiffHunkCount);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Closing_sends_diff_close_only_while_a_diff_is_open()
    {
        await StartAsync("a\n");
        await _ui.RunAsync(() =>
        {
            Session.CloseDiff();
            return Task.CompletedTask;
        });
        Assert.Equal(0, _page.Count("diff.close"));

        await OnUi(() => Session.OpenDiffAsync("b\n"));
        await _ui.RunAsync(() =>
        {
            Session.CloseDiff();
            return Task.CompletedTask;
        });

        await _page.WaitForAsync("diff.close");
        Assert.Equal(Session.DocId, _page.LastEvent(BridgeMessages.DiffClose)!.DocId);
    }

    [Fact]
    public async Task A_state_event_for_another_document_is_ignored()
    {
        await StartAsync("a\n");
        await OnUi(() => Session.OpenDiffAsync("b\n"));

        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = "someone-else", Open = false, HunkCount = 0, CloseReason = DiffCloseReason.User });
        await Task.Delay(50, TestContext.Current.CancellationToken);

        await _ui.RunAsync(() =>
        {
            Assert.True(Session.IsDiffOpen);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_page_that_refuses_the_diff_leaves_it_closed()
    {
        await StartAsync("a\n");
        _page.DiffOpenError = new BridgeError { Code = ErrorCode.NotFound, Message = "no such document" };

        bool opened = await OnUi(() => Session.OpenDiffAsync("b\n"));

        Assert.False(opened);
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsDiffOpen);
            return Task.CompletedTask;
        });
        Assert.Empty(_states);
    }

    [Fact]
    public async Task Without_an_open_page_document_nothing_is_sent_and_the_answer_is_false()
    {
        await StartAsync("a\n", connect: false);

        bool opened = await OnUi(() => Session.OpenDiffAsync("b\n"));

        Assert.False(opened);
        Assert.Empty(_page.DiffOpens);
    }

    [Fact]
    public async Task A_new_page_load_ends_the_diff()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenDiffAsync("a\nc\n"));
        await _ui.RunAsync(() =>
        {
            Assert.True(Session.IsDiffOpen);
            return Task.CompletedTask;
        });

        await _page.ConnectAsync(); // a reload: the page has no diff view any more
        await _page.WaitForAsync("doc.open", 2);

        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsDiffOpen);
            Assert.Equal(0, Session.DiffHunkCount);
            return Task.CompletedTask;
        });
        Assert.False(_states[^1].IsOpen);
    }

    [Fact]
    public async Task Comparing_with_an_older_version_says_so_to_the_page_and_the_tab_follows_the_count()
    {
        await StartAsync("a\nb\n");
        await _ui.RunAsync(() =>
        {
            Assert.Empty(_tab!.HistoryPanel.ViewStatusText); // creates the panel, which then follows
            return Task.CompletedTask;
        });

        Assert.True(await OnUi(() => Session.OpenComparisonAsync("a\r\nB\r\n", "14:02 · agent")));

        DiffOpenPayload sent = Assert.Single(_page.DiffOpens);
        Assert.Equal((DiffKind.History, "a\r\nB\r\n", "14:02 · agent"), (sent.Kind, sent.DiskText, sent.DiskLabel));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(DiffKind.History, Session.OpenDiffKind);
            Assert.True(_tab!.IsDiffViewOpen);
            Assert.True(_tab.IsComparisonOpen);
            Assert.Equal("Comparing with your text...", _tab.HistoryPanel.ViewStatusText);
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = true, HunkCount = 2, Kind = DiffKind.History });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.HistoryPanel.ViewStatusText.StartsWith("Comparing with your text: 2 changes", StringComparison.Ordinal), "the count in the panel"));

        await _ui.RunAsync(() =>
        {
            Session.CloseDiff();
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("diff.close");
        await _page.SendEventAsync(BridgeMessages.DiffState, new DiffStatePayload { DocId = Session.DocId, Open = false, HunkCount = 0, CloseReason = DiffCloseReason.Host, Kind = DiffKind.History });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => !_tab!.IsDiffViewOpen, "the tab to see it close"));
        await _ui.RunAsync(() =>
        {
            Assert.Empty(_tab!.HistoryPanel.ViewStatusText);
            Assert.False(_tab.IsComparisonOpen);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Showing_the_disk_text_instead_ends_the_comparison_and_the_tab_still_shows_a_diff()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenComparisonAsync("a\n", "14:02"));

        Assert.True(await OnUi(() => Session.OpenDiffAsync("a\nc\n", "On disk")));

        Assert.Null(_page.DiffOpens.Last().Kind); // the wire is as before for the file on disk
        await _ui.RunAsync(() =>
        {
            Assert.Equal(DiffKind.Disk, Session.OpenDiffKind);
            Assert.True(_tab!.IsDiffViewOpen); // an HTML or LaTeX tab in Rendered mode shows its editor page (TabEditor.Panes)
            Assert.False(_tab.IsComparisonOpen);
            Assert.Empty(_tab.HistoryPanel.ViewStatusText);
            return Task.CompletedTask;
        });
        Assert.Contains(_states, s => s.IsOpen);

        await _page.ConnectAsync(); // a reload of the page
        await _page.WaitForAsync("doc.open", 2);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => !_tab!.IsDiffViewOpen, "the tab to see the diff go"));
    }

    [Fact]
    public async Task A_comparison_waits_for_a_page_that_is_still_loading()
    {
        await StartAsync("a\n", connect: false);

        Task<bool> opening = OnUi(() => Session.OpenComparisonAsync("b\n", "14:02"));
        await _page.ConnectAsync();

        Assert.True(await opening);
        Assert.Equal("b\n", Assert.Single(_page.DiffOpens).DiskText);
    }

    [Fact]
    public async Task A_reverted_change_is_unsaved_until_saved_and_the_save_keeps_every_other_byte()
    {
        await StartAsync("one\nTWO\r\nthree\r\nlast");
        string path = _tab!.FilePath!;
        await OnUi(() => Session.OpenComparisonAsync("one\ntwo\nthree\nlast", "14:02"));

        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(2, 1, 2, 4, "two"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.IsDirty, "Core to take the revert"));

        Assert.Equal("one\nTWO\r\nthree\r\nlast", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)); // a revert writes nothing
        Assert.True(await OnUi(() => _tab!.SaveAsync(TestContext.Current.CancellationToken)));
        Assert.Equal("one\ntwo\r\nthree\r\nlast"u8.ToArray(), await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Accepting_a_change_in_the_view_reaches_Core_as_an_ordinary_user_edit()
    {
        await StartAsync("one\ntwo\n");
        await OnUi(() => Session.OpenDiffAsync("one\nTWO\n"));

        // What the page does for "Accept change": one user edit that replaces the buffer's line with the disk's.
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(2, 1, 2, 4, "TWO"));

        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _tab!.Document.Text == "one\nTWO\n", "Core to take the edit"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal("one\nTWO\n", _tab!.Document.Text);
            Assert.True(_tab.IsDirty);
            return Task.CompletedTask;
        });
    }
}
