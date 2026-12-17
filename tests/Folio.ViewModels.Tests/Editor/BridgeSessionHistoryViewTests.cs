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
/// The host end of the read-only version views (folio-d64.1.3, ADR 0833): <see cref="BridgeSession.OpenVersionDiffAsync"/>,
/// <see cref="BridgeSession.OpenVersionAsync"/> and <see cref="BridgeSession.CloseHistoryView"/> against a scripted page over a real
/// <see cref="BridgeEndpoint"/>, and the <c>history.state</c> events that keep <see cref="BridgeSession.HistoryView"/> current.
/// There is no panel yet (folio-d64.1.4); these views never carry an edit, so none of them may touch the document.
/// </summary>
public sealed class BridgeSessionHistoryViewTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly List<HistoryViewStateChangedEventArgs> _states = [];
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    private BridgeSession Session => _session!;

    private static HistoryVersion V(string text, string label = "14:02 · agent", string language = "markdown") =>
        new() { Text = text, Label = label, LanguageId = language };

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

    private async Task StartAsync(string text, bool connect = true, BridgeSessionOptions? options = null)
    {
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, options ?? new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _session.HistoryViewStateChanged += (_, e) => _states.Add(e);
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
    public async Task Opening_a_diff_sends_both_versions_exactly_for_this_document_and_marks_it_open()
    {
        await StartAsync("# Title\nbody\n");
        const string older = "# Title\r\nold\r\n";
        const string newer = "# Title\nnew\n";

        HistoryViewKind? kind = await OnUi(() => Session.OpenVersionDiffAsync(V(older, "14:02 · agent"), V(newer, "14:09 · you"), differOnlyInEncoding: true));

        Assert.Equal(HistoryViewKind.Diff, kind);
        HistoryOpenDiffPayload sent = Assert.Single(_page.HistoryDiffOpens);
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal(older, sent.Left.Text); // line terminators are not normalised
        Assert.Equal("14:02 · agent", sent.Left.Label);
        Assert.Equal("markdown", sent.Left.LanguageId);
        Assert.Equal(newer, sent.Right.Text);
        Assert.Equal("14:09 · you", sent.Right.Label);
        Assert.True(sent.DiffersOnlyInEncoding);
        await _ui.RunAsync(() =>
        {
            Assert.Equal(HistoryViewKind.Diff, Session.HistoryView);
            return Task.CompletedTask;
        });
        Assert.Contains(_states, s => s.Kind == HistoryViewKind.Diff);
    }

    [Fact]
    public async Task The_encoding_flag_is_left_out_of_the_message_when_it_is_not_set()
    {
        await StartAsync("a\n");

        await OnUi(() => Session.OpenVersionDiffAsync(V("a\n"), V("b\n")));

        Assert.Null(Assert.Single(_page.HistoryDiffOpens).DiffersOnlyInEncoding);
    }

    [Fact]
    public async Task Opening_one_version_reports_what_the_page_chose()
    {
        await StartAsync("a\n");

        HistoryViewKind? rendered = await OnUi(() => Session.OpenVersionAsync(V("# One\n")));
        _page.VersionAnswer = HistoryViewKind.Text;
        HistoryViewKind? text = await OnUi(() => Session.OpenVersionAsync(V("<p>x</p>\n", "14:03 · agent", "html")));

        Assert.Equal(HistoryViewKind.Rendered, rendered);
        Assert.Equal(HistoryViewKind.Text, text);
        Assert.Equal(["markdown", "html"], _page.HistoryVersionOpens.Select(p => p.Version.LanguageId));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(HistoryViewKind.Text, Session.HistoryView);
            Assert.Equal(0, Session.HistoryChangeCount);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_large_version_travels_in_chunks_and_arrives_whole()
    {
        await StartAsync("start\n");
        string big = string.Concat(Enumerable.Range(0, 120_000).Select(i => $"line {i} of the generated version\n"));
        Assert.True(big.Length > 2 * ProtocolConstants.ChunkChars);

        await OnUi(() => Session.OpenVersionDiffAsync(V(big), V("small\n")));

        Assert.True(_page.ChunkEvents >= 2, "the text should not have gone as one message");
        Assert.Equal(big, Assert.Single(_page.HistoryDiffOpens).Left.Text);
    }

    [Fact]
    public async Task The_page_reports_the_change_count_and_position_and_the_session_follows()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenVersionDiffAsync(V("a\n"), V("b\n")));

        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = Session.DocId, Open = true, Kind = HistoryViewKind.Diff, ChangeCount = 5, CurrentChange = 1 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.HistoryChangeCount == 5, "the change count"));
        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = Session.DocId, Open = true, Kind = HistoryViewKind.Diff, ChangeCount = 5, CurrentChange = 2 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.HistoryCurrentChange == 2, "the current change"));

        Assert.Equal([1, 2], _states.Where(s => s.ChangeCount == 5).Select(s => s.CurrentChange));
    }

    [Fact]
    public async Task The_user_closing_the_view_clears_the_state_and_says_why()
    {
        await StartAsync("a\n");
        await OnUi(() => Session.OpenVersionAsync(V("# One\n")));

        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = Session.DocId, Open = false, CloseReason = DiffCloseReason.User });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.HistoryView is null, "the view to close"));

        Assert.Null(_states[^1].Kind);
        Assert.Equal(DiffCloseReason.User, _states[^1].CloseReason);
    }

    [Fact]
    public async Task Closing_sends_history_close_only_while_a_view_is_open()
    {
        await StartAsync("a\n");
        await _ui.RunAsync(() =>
        {
            Session.CloseHistoryView();
            return Task.CompletedTask;
        });
        Assert.Equal(0, _page.Count("history.close"));

        await OnUi(() => Session.OpenVersionAsync(V("# One\n")));
        await _ui.RunAsync(() =>
        {
            Session.CloseHistoryView();
            return Task.CompletedTask;
        });

        await _page.WaitForAsync("history.close");
        Assert.Equal(Session.DocId, _page.LastEvent(BridgeMessages.HistoryClose)!.DocId);
    }

    [Fact]
    public async Task A_state_event_for_another_document_is_ignored()
    {
        await StartAsync("a\n");
        await OnUi(() => Session.OpenVersionAsync(V("# One\n")));

        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = "someone-else", Open = false, CloseReason = DiffCloseReason.User });
        await Task.Delay(50, TestContext.Current.CancellationToken);

        await _ui.RunAsync(() =>
        {
            Assert.Equal(HistoryViewKind.Rendered, Session.HistoryView);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_page_that_refuses_leaves_the_view_closed_and_the_answer_null()
    {
        await StartAsync("a\n");
        _page.HistoryOpenError = new BridgeError { Code = ErrorCode.NotFound, Message = "no such document" };

        HistoryViewKind? diff = await OnUi(() => Session.OpenVersionDiffAsync(V("a\n"), V("b\n")));
        HistoryViewKind? one = await OnUi(() => Session.OpenVersionAsync(V("a\n")));

        Assert.Null(diff);
        Assert.Null(one);
        await _ui.RunAsync(() =>
        {
            Assert.Null(Session.HistoryView);
            return Task.CompletedTask;
        });
        Assert.Empty(_states);
    }

    [Fact]
    public async Task Without_an_open_page_document_nothing_is_sent_and_the_answer_is_null()
    {
        await StartAsync("a\n", connect: false, new BridgeSessionOptions { PageOpenWaitTimeout = TimeSpan.FromMilliseconds(300) });

        HistoryViewKind? kind = await OnUi(() => Session.OpenVersionAsync(V("a\n"))); // waits for the page, which never comes

        Assert.Null(kind);
        Assert.Empty(_page.HistoryVersionOpens);
    }

    [Fact]
    public async Task A_new_page_load_ends_the_view()
    {
        await StartAsync("a\nb\n");
        await OnUi(() => Session.OpenVersionAsync(V("# One\n")));

        await _page.ConnectAsync(); // a reload: the page has no history view any more
        await _page.WaitForAsync("doc.open", 2);

        await _ui.RunAsync(() =>
        {
            Assert.Null(Session.HistoryView);
            return Task.CompletedTask;
        });
        Assert.Null(_states[^1].Kind);
    }

    [Fact]
    public async Task Showing_versions_never_changes_the_document_or_its_dirty_state()
    {
        await StartAsync("one\ntwo\n");
        long versionBefore = 0;
        await _ui.RunAsync(() =>
        {
            versionBefore = Session.Version;
            return Task.CompletedTask;
        });

        await OnUi(() => Session.OpenVersionDiffAsync(V("one\nTWO\n"), V("completely different\n")));
        await OnUi(() => Session.OpenVersionAsync(V("# Heading\n")));
        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = Session.DocId, Open = false, CloseReason = DiffCloseReason.User });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.HistoryView is null, "the view to close"));

        await _ui.RunAsync(() =>
        {
            Assert.Equal("one\ntwo\n", _tab!.Document.Text);
            Assert.False(_tab.IsDirty);
            Assert.Equal(versionBefore, Session.Version);
            return Task.CompletedTask;
        });
        Assert.Equal(0, _page.Count("doc.applyEdits"));
    }

    [Fact]
    public async Task The_page_state_reaches_the_tab_so_the_shell_can_lay_out_the_version_view()
    {
        await StartAsync("a\n");
        await OnUi(() => Session.OpenVersionAsync(V("# One\n")));
        await _ui.RunAsync(() =>
        {
            Assert.True(_tab!.IsHistoryViewOpen); // an HTML or LaTeX tab then shows its editor page (TabEditor.Panes)
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.HistoryState, new HistoryStatePayload { DocId = Session.DocId, Open = false, CloseReason = DiffCloseReason.User });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => !_tab!.IsHistoryViewOpen, "the tab to see the view close"));
    }

    [Fact]
    public async Task Restore_goes_to_the_page_as_one_apply_edits_batch_and_leaves_the_tab_dirty_without_writing_the_file()
    {
        await StartAsync("one\ntwo\nthree\n");
        string path = _tab!.FilePath!;
        PageEditOutcome outcome = await OnUi(() =>
        {
            TextDocument current = _tab.Document;
            TextDocument target = TextDocument.Create("one\nTWO\nthree\nfour\n", current.Encoding, current.NewLineEnding, current.Disk);
            return _tab.RestoreVersionAsync(current, target);
        });

        Assert.Equal(PageEditOutcome.Applied, outcome);
        DocApplyEditsPayload batch = Assert.Single(_page.ApplyEdits); // one batch: Monaco records it as one undo step
        Assert.Equal(ApplyEditsReason.Revert, batch.Reason);
        Assert.False(batch.Highlight);
        Assert.Equal("one\nTWO\nthree\nfour\n", _page.Text);
        await _ui.RunAsync(() =>
        {
            Assert.Equal("one\nTWO\nthree\nfour\n", _tab.Document.Text);
            Assert.True(_tab.IsDirty);
            return Task.CompletedTask;
        });
        Assert.Equal("one\ntwo\nthree\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_view_asked_for_while_the_page_loads_is_sent_once_the_page_holds_the_document_and_only_the_newest()
    {
        await StartAsync("a\n", connect: false);

        Task<HistoryViewKind?> older = OnUi(() => Session.OpenVersionAsync(V("# Older\n")));
        Task<HistoryViewKind?> newer = OnUi(() => Session.OpenVersionDiffAsync(V("a\n"), V("b\n")));
        await Task.Delay(100, TestContext.Current.CancellationToken); // both are waiting for the page
        Assert.False(older.IsCompleted);

        await _page.ConnectAsync(); // the page finishes loading and opens the document
        await _page.WaitForAsync("doc.open");

        Assert.Null(await older); // superseded while it waited: never sent
        Assert.Equal(HistoryViewKind.Diff, await newer);
        Assert.Empty(_page.HistoryVersionOpens);
        Assert.Single(_page.HistoryDiffOpens);
        await _ui.RunAsync(() =>
        {
            Assert.True(_tab!.IsHistoryViewOpen);
            return Task.CompletedTask;
        });
    }
}
