using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Records what the coordinator hands to the store; the exit result is scripted.</summary>
internal sealed class FakePersistence : ISessionPersistence
{
    public bool HotExitEnabled { get; set; } = true;

    public List<SessionSnapshot> Updates { get; } = [];

    public List<SessionSnapshot> Exits { get; } = [];

    public int CompleteRestoreCalls { get; private set; }

    public int ResumeCalls { get; private set; }

    /// <summary>Builds the result of each ExitAsync; default: succeeded, nothing unprotected.</summary>
    public Func<SessionSnapshot, SessionFlushResult> ExitResult { get; set; } =
        _ => new SessionFlushResult(true, true, [], 0, 0, 0, []);

    public void Update(SessionSnapshot snapshot) => Updates.Add(snapshot);

    public Task<SessionFlushResult> ExitAsync(SessionSnapshot finalSnapshot, CancellationToken cancellationToken)
    {
        Exits.Add(finalSnapshot);
        return Task.FromResult(ExitResult(finalSnapshot));
    }

    public List<(SessionSnapshot Snapshot, TimeSpan Bound)> WritesNow { get; } = [];

    /// <summary>The result of each WriteNow; null: not written in time.</summary>
    public Func<SessionSnapshot, SessionFlushResult?> WriteNowResult { get; set; } =
        _ => new SessionFlushResult(true, true, [], 0, 0, 0, []);

    public SessionFlushResult? WriteNow(SessionSnapshot snapshot, TimeSpan timeout)
    {
        WritesNow.Add((snapshot, timeout));
        return WriteNowResult(snapshot);
    }

    public void CompleteRestore() => CompleteRestoreCalls++;

    public void Resume() => ResumeCalls++;
}

public sealed class SessionCoordinatorTests
{
    private static readonly IReadOnlyList<PlacementRect> OneMonitor = [new PlacementRect(0, 0, 1920, 1040)];

    // ---- failing writes (folio-yzu.3, ADR 0855) ----

    [Fact]
    public void Repeated_failed_writes_show_which_tabs_are_not_protected_until_a_write_works()
    {
        using var t = new TestApp();
        t.App.AttachRecoveryNotice(new RecoveryNoticeViewModel(_ => true, @"C:\logs"));
        RecoveryNoticeViewModel notice = t.App.RecoveryNotice!;
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "typed")]);
        SessionFlushResult Failed(int times) => new(true, true, [SessionCoordinator.TabIdOf(tab)], 0, 0, 0, [])
        {
            AtRiskTabIds = [SessionCoordinator.TabIdOf(tab)], ConsecutiveFailures = times,
        };
        void Note(SessionFlushResult result)
        {
            session.NoteWriteResult(result, @"C:\logs\folio.log");
        }

        Note(Failed(1));
        Note(Failed(2));
        Assert.False(notice.IsNoticeVisible); // a hiccup

        Note(Failed(3));
        Assert.Equal(RecoveryNoticeKind.UnsavedTextNotProtected, notice.Kind);
        Assert.Contains(tab.Title, notice.Message, StringComparison.Ordinal);
        Assert.Equal(@"C:\logs\folio.log", notice.DetailsPath);
        notice.ShowEditorRestarted(null);
        Assert.Equal(RecoveryNoticeKind.UnsavedTextNotProtected, notice.Kind); // nothing less urgent replaces it

        notice.DismissCommand.Execute(null);
        Note(Failed(4));
        Assert.False(notice.IsNoticeVisible); // dismissed for this run of failures

        Note(new SessionFlushResult(true, true, [], 1, 0, 0, []));
        Note(Failed(3));
        Assert.True(notice.IsNoticeVisible); // a new run of failures
        Note(new SessionFlushResult(true, true, [], 1, 0, 0, []));
        Assert.False(notice.IsNoticeVisible);
        Assert.Empty(t.Dialogs.Errors);
    }

    // ---- snapshot building ----

    [Fact]
    public async Task The_snapshot_has_windows_tabs_ids_paths_untitled_numbers_view_modes_active_indexes_and_placement()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        var placement = new WindowPlacement(new PlacementRect(10, 20, 800, 600), IsMaximized: true, new PlacementRect(0, 0, 1920, 1040));
        WindowViewModel w1 = t.App.NewWindow(placement);
        string md = t.Temp.Write("a.md", "# a\n");
        DocumentTabViewModel a = (await w1.OpenDocumentAsync(md, Ct)).Tab!;
        a.ViewMode = ViewMode.Split;
        a.ViewState = new TabViewState { CaretLine = 3, CaretColumn = 2, FirstVisibleLine = 1 };
        DocumentTabViewModel u = w1.NewDocument();
        u.ApplyEdits([new TextEdit(1, 1, 1, 1, "hello")]);
        w1.ActiveTab = a;
        WindowViewModel w2 = t.App.NewWindow();
        t.App.NotifyWindowActivated(w1);

        SessionSnapshot snapshot = session.BuildSnapshot();

        Assert.Equal(2, snapshot.Windows.Count);
        Assert.Equal(0, snapshot.ActiveWindowIndex);
        WindowSnapshot first = snapshot.Windows[0];
        Assert.Equal(placement, first.Placement);
        Assert.Equal(0, first.ActiveTabIndex);
        Assert.Equal(2, first.Tabs.Count);

        TabSnapshot fileTab = first.Tabs[0];
        Assert.Equal(a.Id.ToString("N"), fileTab.TabId);
        Assert.Same(a.Document, fileTab.Document); // no copy of the text
        Assert.False(fileTab.IsDirty);
        Assert.Equal(md, fileTab.Path, ignoreCase: true);
        Assert.Null(fileTab.UntitledNumber);
        Assert.Equal("split", fileTab.ViewMode);
        Assert.Equal(3, fileTab.ViewState.CaretLine);

        TabSnapshot untitled = first.Tabs[1];
        Assert.True(untitled.IsDirty);
        Assert.Null(untitled.Path);
        Assert.Equal(u.UntitledNumber, untitled.UntitledNumber);
        Assert.Equal("raw", untitled.ViewMode);

        Assert.Empty(snapshot.Windows[1].Tabs);
        Assert.Null(snapshot.Windows[1].Placement);
        Assert.NotSame(w2, w1);
    }

    [Fact]
    public void Discarded_tabs_are_stored_clean_and_discarded_untitled_tabs_are_left_out()
    {
        using var t = new TestApp();
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel kept = w.NewDocument();
        kept.ApplyEdits([new TextEdit(1, 1, 1, 1, "keep")]);
        DocumentTabViewModel dropped = w.NewDocument();
        dropped.ApplyEdits([new TextEdit(1, 1, 1, 1, "drop")]);
        w.ActiveTab = dropped;

        SessionSnapshot snapshot = session.BuildSnapshot(new HashSet<DocumentTabViewModel> { dropped });

        TabSnapshot only = Assert.Single(snapshot.Windows[0].Tabs);
        Assert.Equal(kept.Id.ToString("N"), only.TabId);
        Assert.Equal(0, snapshot.Windows[0].ActiveTabIndex);
    }

    // ---- updates while running ----

    [Fact]
    public async Task Every_kind_of_change_sends_a_snapshot_and_changes_in_one_dispatcher_turn_send_one()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w1 = t.App.NewWindow();
        session.Start();
        Assert.Single(store.Updates);

        string md = t.Temp.Write("a.md", "a\n");
        DocumentTabViewModel a = (await w1.OpenDocumentAsync(md, Ct)).Tab!;
        DocumentTabViewModel b = w1.NewDocument();
        int Count() => store.Updates.Count;

        void Expect(Action change, string what)
        {
            int before = Count();
            change();
            Assert.True(Count() > before, what + " did not send a snapshot");
        }

        Expect(() => w1.ActiveTab = a, "activate tab");
        Expect(() => w1.MoveTab(a, 1), "move tab");
        Expect(() => b.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]), "edit");
        Assert.Equal(ViewMode.Rendered, a.ViewMode); // view.defaultMode (ADR 0733), so the change below is to Raw
        Expect(() => a.ViewMode = ViewMode.Raw, "view mode");
        Expect(() => a.ViewState = new TabViewState { FirstVisibleLine = 9 }, "view state");
        Expect(() => w1.Placement = new WindowPlacement(new PlacementRect(1, 2, 300, 200), false), "placement");
        WindowViewModel w2 = null!;
        Expect(() => w2 = t.App.NewWindow(), "new window");
        Expect(() => t.App.NotifyWindowActivated(w1), "window activation");
        Expect(() => t.App.MoveTabToWindow(a, w2, 0), "move tab to another window");
        Expect(() => a.ViewMode = ViewMode.Split, "view mode of a moved tab");

        // Coalescing: a burst inside one dispatcher turn is one snapshot, built when the turn runs.
        t.Dispatcher.Deferred = true;
        int start = Count();
        for (int i = 0; i < 50; i++)
        {
            a.ViewState = new TabViewState { FirstVisibleLine = i + 1 };
        }

        Assert.Equal(start, Count());
        Assert.Equal(1, t.Dispatcher.Pending);
        t.Dispatcher.Pump();
        Assert.Equal(start + 1, Count());
        Assert.Equal(50, store.Updates[^1].Windows.SelectMany(x => x.Tabs).Single(x => x.TabId == a.Id.ToString("N")).ViewState.FirstVisibleLine);
    }

    [Fact]
    public void PushNow_hands_the_store_the_edit_of_this_turn_without_waiting_for_the_dispatcher()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        Assert.False(session.PushNow()); // not tracking yet (before restore)
        session.Start();
        DocumentTabViewModel tab = w.NewDocument();

        // The crash comes in the same dispatcher turn as the edit (ADR 0800).
        t.Dispatcher.Deferred = true;
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "typed just now")]);
        int before = store.Updates.Count;

        Assert.True(session.PushNow());

        Assert.Equal(before + 1, store.Updates.Count);
        TabSnapshot pushed = store.Updates[^1].Windows.SelectMany(x => x.Tabs).Single(x => x.TabId == tab.Id.ToString("N"));
        Assert.True(pushed.IsDirty);
        Assert.Equal("typed just now", pushed.Document.Text);

        session.Dispose();
        Assert.False(session.PushNow());
    }

    [Fact]
    public async Task A_closed_tab_is_no_longer_observed()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel tab = w.NewDocument();
        Assert.True(await w.CloseTabAsync(tab, Ct));
        int count = store.Updates.Count;

        tab.ViewState = new TabViewState { CaretLine = 2 };

        Assert.Equal(count, store.Updates.Count);
    }

    // ---- restore ----

    [Fact]
    public async Task A_session_written_by_the_store_is_restored_byte_exact_with_dirty_state_ids_and_view_modes()
    {
        using var t = new TestApp();
        AppPaths paths = PathsOf(t);
        string cleanPath = t.Temp.Write("clean.md", "clean\n");
        // A UTF-8 BOM file with CRLF and a lone CR: the restored buffer must keep every line ending.
        string dirtyPath = t.Temp.Write("dirty.md", [0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\r', (byte)'\n', (byte)'b', (byte)'\r', (byte)'c', (byte)'\r', (byte)'\n']);
        TextDocument clean = await LoadAsync(cleanPath);
        TextDocument original = await LoadAsync(dirtyPath);
        TextDocument edited = original.ApplyEdits([new TextEdit(1, 2, 1, 2, "!")]);
        TextDocument untitled = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);
        Guid cleanId = Guid.NewGuid(), dirtyId = Guid.NewGuid(), untitledId = Guid.NewGuid();

        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(new SessionSnapshot(
            [
                new WindowSnapshot(new WindowPlacement(new PlacementRect(5000, 100, 800, 600), false, new PlacementRect(3840, 0, 1920, 1040)),
                [
                    new TabSnapshot(cleanId.ToString("N"), clean, false) { Path = cleanPath, ViewMode = "split" },
                    new TabSnapshot(dirtyId.ToString("N"), edited, true) { Path = dirtyPath, ViewMode = "rendered", ViewState = new TabViewState { CaretLine = 2 } },
                    new TabSnapshot(untitledId.ToString("N"), untitled, true) { UntitledNumber = 4 },
                ], ActiveTabIndex: 1),
            ]), Ct);
        }

        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(result, OneMonitor, Ct);

        Assert.Empty(report.Notices);
        Assert.Equal(1, report.WindowsRestored);
        Assert.Equal(3, report.TabsRestored);
        Assert.Equal(2, report.DirtyTabsRestored);
        WindowViewModel w = Assert.Single(t.App.Windows);
        Assert.Equal(["clean.md", "dirty.md", "Untitled-4"], w.Tabs.Select(x => x.Title));
        Assert.Same(w.Tabs[1], w.ActiveTab);

        DocumentTabViewModel c = w.Tabs[0], d = w.Tabs[1], u = w.Tabs[2];
        Assert.Equal([cleanId, dirtyId, untitledId], w.Tabs.Select(x => x.Id));
        Assert.False(c.IsDirty);
        Assert.Equal(ViewMode.Split, c.ViewMode);

        Assert.True(d.IsDirty);
        Assert.False(d.IsBaselineUnknown); // the file is unchanged, so it is the baseline
        Assert.False(d.IsExternallyChanged);
        Assert.Equal(ViewMode.Rendered, d.ViewMode);
        Assert.Equal(2, d.ViewState.CaretLine);
        Assert.Equal(edited.Text, d.Document.Text);
        Assert.Equal(edited.Encoding, d.Document.Encoding);
        Assert.Equal(edited.LineCount, d.Document.LineCount);
        Assert.Equal(DocumentCodec.Encode(edited).Sha256, DocumentCodec.Encode(d.Document).Sha256); // byte-exact save content

        // Undoing the edit makes it clean: the baseline is the disk file.
        d.ApplyEdits([new TextEdit(1, 2, 1, 3, string.Empty)]);
        Assert.False(d.IsDirty);

        Assert.True(u.IsDirty);
        Assert.Equal(4, u.UntitledNumber);
        Assert.Equal("draft", u.Document.Text);
        Assert.Equal("Untitled-5", w.NewDocument().Title); // numbers continue above restored ones

        // Placement was on a monitor that is gone: fitted onto the current one.
        Assert.NotNull(w.Placement);
        Assert.Equal(new PlacementRect(1120, 100, 800, 600), w.Placement!.Bounds); // old offset 1160, clamped inside
        Assert.Equal(1, store.CompleteRestoreCalls);
        Assert.NotEmpty(store.Updates); // observing started
    }

    [Fact]
    public async Task Restore_outcomes_map_to_tabs_and_notices()
    {
        using var t = new TestApp();
        string clean = t.Temp.Write("clean.md", "c\n");
        string changed = t.Temp.Write("changed.md", "now different\n");
        string lostBuffer = t.Temp.Write("lost.md", "on disk\n");
        string gone = t.Temp.File("gone.md");
        TextDocument changedBuffer = TextDocument.Create("mine\n", DocumentEncoding.Utf8, LineEnding.Lf,
            new DiskState(changed, new string('0', 64), 6, DateTime.UtcNow));

        SessionRestoreResult result = Result(
            Window(1,
                Tab(new TabRestoreOutcome.Clean(clean)),
                Tab(new TabRestoreOutcome.DirtyRestored(changedBuffer, changedBuffer.Disk, DiskChange.Changed)),
                Tab(new TabRestoreOutcome.Missing(gone)),
                Tab(new TabRestoreOutcome.BufferUnavailable(lostBuffer, "corrupt") { KeptAt = @"C:\kept\lost.fhx" }),
                Tab(new TabRestoreOutcome.BufferUnavailable(null, "missing"))));
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(result, OneMonitor, Ct);

        WindowViewModel w = Assert.Single(t.App.Windows);
        Assert.Equal(["clean.md", "changed.md", "lost.md"], w.Tabs.Select(x => x.Title));
        Assert.Same(w.Tabs[1], w.ActiveTab); // session index 1

        DocumentTabViewModel ch = w.Tabs[1];
        Assert.True(ch.IsDirty);
        Assert.True(ch.IsBaselineUnknown);
        Assert.True(ch.IsExternallyChanged);
        Assert.Equal("mine\n", ch.Document.Text);
        ch.ApplyEdits([new TextEdit(1, 1, 2, 1, "now different\n")]);
        Assert.True(ch.IsDirty); // baseline unknown: stays dirty until saved or reverted

        Assert.False(w.Tabs[2].IsDirty);
        Assert.Equal("on disk\n", w.Tabs[2].Document.Text);

        Assert.Equal(4, report.Notices.Count);
        Assert.Contains(report.Notices, n => n.Contains("changed.md", StringComparison.Ordinal) && n.Contains("changed on disk", StringComparison.Ordinal));
        Assert.Contains(report.Notices, n => n.Contains("gone.md", StringComparison.Ordinal) && n.Contains("no longer exists", StringComparison.Ordinal));
        Assert.Contains(report.Notices, n => n.Contains("lost.md", StringComparison.Ordinal) && n.Contains("unsaved changes", StringComparison.Ordinal) && n.Contains("damaged", StringComparison.Ordinal)
            && n.EndsWith(@"C:\kept\lost.fhx", StringComparison.Ordinal)); // the user can find the copy (ADR 0855)
        Assert.Contains(report.Notices, n => n.Contains("untitled", StringComparison.Ordinal));

        await session.ShowNoticesAsync(report);
        Assert.Equal("Restoring the last session", Assert.Single(t.Dialogs.Errors).Title);
    }

    [Fact]
    public async Task Recovered_buffers_open_as_dirty_tabs_in_the_active_window_or_replace_the_same_tab()
    {
        using var t = new TestApp();
        string file = t.Temp.Write("a.md", "disk\n");
        TextDocument disk = await LoadAsync(file);
        Guid sameTab = Guid.NewGuid();
        var newer = new RecoveredBuffer("x.fhx", sameTab.ToString("N"), disk.ApplyEdits([new TextEdit(1, 1, 1, 1, "newer ")]), DateTime.UtcNow);
        var orphan = new RecoveredBuffer("y.fhx", Guid.NewGuid().ToString("N"), TextDocument.Create("orphan", DocumentEncoding.Utf8, LineEnding.Lf), DateTime.UtcNow);

        SessionRestoreResult result = Result(
            Window(0, Tab(new TabRestoreOutcome.Clean(file), sameTab)),
            Window(0)) with { ActiveWindowIndex = 1, RecoveredBuffers = [newer, orphan] };
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);

        await session.RestoreAsync(result, OneMonitor, Ct);

        WindowViewModel first = t.App.Windows[0], second = t.App.Windows[1];
        DocumentTabViewModel replaced = Assert.Single(first.Tabs);
        Assert.Equal(sameTab, replaced.Id);
        Assert.Equal("newer disk\n", replaced.Document.Text);
        Assert.True(replaced.IsDirty);
        Assert.False(replaced.IsBaselineUnknown); // the file still has the bytes the buffer was based on

        DocumentTabViewModel recovered = Assert.Single(second.Tabs);
        Assert.True(recovered.IsDirty);
        Assert.Equal("orphan", recovered.Document.Text);
        Assert.Same(second, t.App.MostRecentWindow);
        Assert.Contains(second, t.WindowManager.Activated);
    }

    [Fact]
    public async Task An_empty_restore_creates_no_window_and_still_starts_observing()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(
            new SessionRestoreResult(null, [], 0, [], []), OneMonitor, Ct);

        Assert.Equal(0, report.WindowsRestored);
        Assert.Empty(t.App.Windows);
        t.App.NewWindow();
        Assert.NotEmpty(store.Updates);
    }

    // ---- exit ----

    [Fact]
    public async Task Hot_exit_on_exits_without_a_prompt_and_writes_the_dirty_tabs()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel tab = w.NewDocument();
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "unsaved")]);
        bool shutdown = false;
        t.App.ShutdownRequested += (_, _) => shutdown = true;

        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Empty(t.Dialogs.UnsavedPrompts);
        SessionSnapshot final = Assert.Single(store.Exits);
        Assert.True(Assert.Single(final.Windows[0].Tabs).IsDirty);
        Assert.True(shutdown);
        Assert.Empty(t.App.Windows);
        Assert.Equal(0, store.ResumeCalls);
    }

    [Fact]
    public async Task Hot_exit_on_prompts_only_for_unprotected_tabs_and_dont_save_drops_their_text()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel safe = w.NewDocument();
        safe.ApplyEdits([new TextEdit(1, 1, 1, 1, "safe")]);
        DocumentTabViewModel big = w.NewDocument();
        big.ApplyEdits([new TextEdit(1, 1, 1, 1, "too big")]);
        string bigId = big.Id.ToString("N");
        store.ExitResult = s => new SessionFlushResult(true, true,
            [.. s.Windows.SelectMany(x => x.Tabs).Where(x => x.TabId == bigId && x.IsDirty).Select(x => x.TabId)], 1, 0, 0, []);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);

        Assert.True(await t.App.ExitAsync(Ct));

        IReadOnlyList<UnsavedDocument> prompt = Assert.Single(t.Dialogs.UnsavedPrompts);
        Assert.Equal([big.Title], prompt.Select(p => p.Title));
        Assert.Equal(1, store.ResumeCalls);
        Assert.Equal(2, store.Exits.Count);
        TabSnapshot kept = Assert.Single(store.Exits[1].Windows[0].Tabs); // the discarded untitled tab is gone
        Assert.Equal(safe.Id.ToString("N"), kept.TabId);
        Assert.True(kept.IsDirty);
        Assert.Empty(t.App.Windows);
    }

    [Fact]
    public async Task Hot_exit_on_cancelling_the_prompt_keeps_everything_and_resumes_updates()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel big = w.NewDocument();
        big.ApplyEdits([new TextEdit(1, 1, 1, 1, "too big")]);
        store.ExitResult = _ => new SessionFlushResult(true, true, [big.Id.ToString("N")], 0, 0, 0, []);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        bool shutdown = false;
        t.App.ShutdownRequested += (_, _) => shutdown = true;

        Assert.False(await t.App.ExitAsync(Ct));

        Assert.False(shutdown);
        Assert.Single(t.App.Windows);
        Assert.Equal(1, store.ResumeCalls);
        int count = store.Updates.Count;
        big.ApplyEdits([new TextEdit(1, 1, 1, 1, "more ")]);
        Assert.True(store.Updates.Count > count, "updates must continue after a cancelled exit");
    }

    [Fact]
    public async Task Hot_exit_on_when_the_session_cannot_be_written_asks_about_every_dirty_tab()
    {
        using var t = new TestApp();
        var store = new FakePersistence
        {
            ExitResult = _ => new SessionFlushResult(false, false, [], 0, 0, 0,
                [new SessionDiagnostic(SessionDiagnosticCode.SessionWriteFailed, "disk full")]),
        };
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel a = w.NewDocument();
        a.ApplyEdits([new TextEdit(1, 1, 1, 1, "a")]);
        DocumentTabViewModel b = w.NewDocument();
        b.ApplyEdits([new TextEdit(1, 1, 1, 1, "b")]);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        Assert.False(await t.App.ExitAsync(Ct));

        Assert.Equal("Unsaved changes could not be kept", Assert.Single(t.Dialogs.Errors).Title);
        Assert.Equal(2, Assert.Single(t.Dialogs.UnsavedPrompts).Count);
    }

    [Fact]
    public async Task Hot_exit_off_prompts_first_and_writes_the_layout_without_discarded_text()
    {
        using var t = new TestApp();
        var store = new FakePersistence { HotExitEnabled = false };
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        string md = t.Temp.Write("a.md", "a\n");
        DocumentTabViewModel file = (await w.OpenDocumentAsync(md, Ct)).Tab!;
        file.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]);
        DocumentTabViewModel untitled = w.NewDocument();
        untitled.ApplyEdits([new TextEdit(1, 1, 1, 1, "u")]);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        Assert.False(await t.App.ExitAsync(Ct));
        Assert.Empty(store.Exits); // cancelled before anything was written

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);
        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Equal(2, t.Dialogs.UnsavedPrompts.Count);
        Assert.Equal(2, t.Dialogs.UnsavedPrompts[1].Count);
        TabSnapshot only = Assert.Single(Assert.Single(store.Exits).Windows[0].Tabs);
        Assert.Equal(file.Id.ToString("N"), only.TabId);
        Assert.False(only.IsDirty); // reopens from disk next time
    }

    [Fact]
    public async Task Closing_the_last_window_is_exit_but_closing_one_of_several_prompts()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel d1 = w1.NewDocument();
        d1.ApplyEdits([new TextEdit(1, 1, 1, 1, "one")]);
        DocumentTabViewModel d2 = w2.NewDocument();
        d2.ApplyEdits([new TextEdit(1, 1, 1, 1, "two")]);

        // One of two windows: its dirty tab is asked about, even with hot exit on.
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        Assert.False(await w2.CloseAsync(Ct));
        Assert.Equal([d2.Title], Assert.Single(t.Dialogs.UnsavedPrompts).Select(p => p.Title));
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);
        Assert.True(await w2.CloseAsync(Ct));
        Assert.Empty(store.Exits);

        // The last window: exit semantics, no prompt, the dirty tab is kept for next time.
        Assert.True(await w1.CloseAsync(Ct));
        Assert.Equal(2, t.Dialogs.UnsavedPrompts.Count);
        TabSnapshot kept = Assert.Single(Assert.Single(store.Exits).Windows.SelectMany(x => x.Tabs));
        Assert.Equal(d1.Id.ToString("N"), kept.TabId);
        Assert.True(kept.IsDirty);
    }

    [Fact]
    public async Task With_the_real_store_a_buffer_over_the_limit_is_asked_about_and_the_rest_is_kept()
    {
        using var t = new TestApp();
        AppPaths paths = PathsOf(t);
        using var persistence = new SessionStorePersistence(
            hot => new SessionStore(paths, new SessionStoreOptions { HotExitEnabled = hot, MaxBufferBytes = 4096 }),
            hotExitEnabled: true);
        using var session = new SessionCoordinator(t.App, persistence, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        DocumentTabViewModel small = w.NewDocument();
        small.ApplyEdits([new TextEdit(1, 1, 1, 1, "small")]);
        DocumentTabViewModel huge = w.NewDocument();
        huge.ApplyEdits([new TextEdit(1, 1, 1, 1, new string('x', 10_000))]);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);

        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Equal([huge.Title], Assert.Single(t.Dialogs.UnsavedPrompts).Select(p => p.Title));
        using var reader = new SessionStore(paths);
        SessionRestoreResult restored = await reader.RestoreAsync(Ct);
        TabRestore tab = Assert.Single(Assert.Single(restored.Windows).Tabs);
        Assert.Equal(small.Id.ToString("N"), tab.Tab.TabId);
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tab.Outcome);
        Assert.Equal("small", dirty.Buffer.Text);
    }

    [Fact]
    public async Task With_the_real_store_hot_exit_off_writes_no_buffers()
    {
        using var t = new TestApp();
        AppPaths paths = PathsOf(t);
        using var persistence = new SessionStorePersistence(hot => new SessionStore(paths, new SessionStoreOptions { HotExitEnabled = hot }), hotExitEnabled: true);
        persistence.HotExitEnabled = false; // the setting changed while running
        using var session = new SessionCoordinator(t.App, persistence, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        session.Start();
        w.NewDocument().ApplyEdits([new TextEdit(1, 1, 1, 1, "text")]);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);

        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Single(t.Dialogs.UnsavedPrompts);
        Assert.False(Directory.Exists(paths.HotExitDirectory) && Directory.EnumerateFiles(paths.HotExitDirectory, "*.fhx").Any());
    }

    [Fact]
    public async Task Resume_replaces_an_exited_store_and_keeps_the_hot_exit_setting()
    {
        using var t = new TestApp();
        AppPaths paths = PathsOf(t);
        var made = new List<bool>();
        using var persistence = new SessionStorePersistence(hot =>
        {
            made.Add(hot);
            return new SessionStore(paths, new SessionStoreOptions { HotExitEnabled = hot });
        }, hotExitEnabled: true);
        SessionStore first = persistence.Store;

        persistence.Resume(); // not exited: nothing to do
        Assert.Same(first, persistence.Store);

        persistence.HotExitEnabled = false;
        await persistence.ExitAsync(SessionSnapshot.Empty, Ct);
        persistence.Resume();

        Assert.NotSame(first, persistence.Store);
        Assert.Equal([true, false], made);
        Assert.False(persistence.Store.HotExitEnabled);
    }

    // ---- helpers ----

    internal static AppPaths PathsOf(TestApp t)
    {
        string dataDir = t.Temp.File("appdata");
        return AppPaths.Resolve(dataDir, _ => null, _ => dataDir);
    }

    // ---- workspace folder per window (ADR 0525 addendum, folio-y2u.8) ----

    [Fact]
    public async Task The_snapshot_has_each_windows_workspace_root_and_opening_or_closing_a_folder_sends_one()
    {
        using var t = new TestApp();
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        string folder = Directory.CreateDirectory(t.Temp.File("project")).FullName;
        WindowViewModel withFolder = t.App.NewWindow();
        WindowViewModel without = t.App.NewWindow();
        session.Start();

        int before = store.Updates.Count;
        await withFolder.OpenFolderAsync(folder);
        Assert.True(store.Updates.Count > before, "opening a folder did not send a snapshot");
        SessionSnapshot snapshot = store.Updates[^1];
        Assert.Equal(folder, snapshot.Windows[0].WorkspaceRoot, ignoreCase: true);
        Assert.Null(snapshot.Windows[1].WorkspaceRoot);
        Assert.NotSame(withFolder, without);

        before = store.Updates.Count;
        withFolder.CloseFolder();
        Assert.True(store.Updates.Count > before, "closing a folder did not send a snapshot");
        Assert.All(store.Updates[^1].Windows, w => Assert.Null(w.WorkspaceRoot));
    }

    [Fact]
    public async Task Restore_reopens_each_windows_folder_without_touching_the_recent_folders()
    {
        using var t = new TestApp();
        string a = Directory.CreateDirectory(t.Temp.File("project-a")).FullName;
        string b = Directory.CreateDirectory(t.Temp.File("project-b")).FullName;
        File.WriteAllText(Path.Combine(a, "readme.md"), "# a\n");
        string file = t.Temp.Write("x.md", "x\n");
        SessionRestoreResult result = Result(
            Window(0, Tab(new TabRestoreOutcome.Clean(file))) with { WorkspaceRoot = a },
            Window(0),
            Window(0) with { WorkspaceRoot = b });
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(result, OneMonitor, Ct);

        Assert.Empty(report.Notices);
        Assert.Equal(3, t.App.Windows.Count);
        Assert.Equal(a, t.App.Windows[0].WorkspaceRoot, ignoreCase: true);
        Assert.Null(t.App.Windows[1].WorkspaceRoot);
        Assert.Equal(b, t.App.Windows[2].WorkspaceRoot, ignoreCase: true);
        Assert.True(t.App.Windows[0].IsSidebarVisible);
        Assert.Contains(t.App.Windows[0].Workspace!.Items, i => i.Name == "readme.md"); // the tree was listed
        Assert.Single(t.App.Windows[0].Tabs);
        Assert.Empty(t.Recent.Folders); // putting back an open folder is not "opening" one
    }

    [Fact]
    public async Task A_missing_folder_is_reported_like_a_missing_file_and_does_not_block_the_other_windows()
    {
        using var t = new TestApp();
        string kept = Directory.CreateDirectory(t.Temp.File("kept")).FullName;
        string gone = t.Temp.File("gone");
        string file = t.Temp.Write("x.md", "x\n");
        SessionRestoreResult result = Result(
            Window(0, Tab(new TabRestoreOutcome.Clean(file))) with { WorkspaceRoot = gone, WorkspaceMissing = true },
            Window(0) with { WorkspaceRoot = kept });
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(result, OneMonitor, Ct);

        string notice = Assert.Single(report.Notices);
        Assert.Contains("\"gone\" no longer exists", notice, StringComparison.Ordinal);
        Assert.EndsWith(Environment.NewLine + gone, notice, StringComparison.Ordinal); // full path on its own line, as for files
        Assert.Equal(2, report.WindowsRestored);
        Assert.Null(t.App.Windows[0].WorkspaceRoot);
        Assert.Single(t.App.Windows[0].Tabs); // the window still opens, with its tabs
        Assert.Equal(kept, t.App.Windows[1].WorkspaceRoot, ignoreCase: true);
    }

    [Fact]
    public async Task A_folder_that_vanished_after_the_check_is_reported_and_the_window_opens_without_one()
    {
        using var t = new TestApp();
        string vanished = t.Temp.File("vanished"); // Core saw it, it is gone now (WorkspaceMissing false)
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);

        SessionRestoreReport report = await session.RestoreAsync(Result(Window(0) with { WorkspaceRoot = vanished }), OneMonitor, Ct);

        Assert.Contains("\"vanished\" could not be reopened", Assert.Single(report.Notices), StringComparison.Ordinal);
        WindowViewModel w = Assert.Single(t.App.Windows);
        Assert.Null(w.WorkspaceRoot);
        Assert.False(w.IsSidebarVisible);
    }

    [Fact]
    public async Task With_the_real_store_the_folder_comes_back_after_hot_exit_and_a_torn_off_window_has_none()
    {
        using var t = new TestApp();
        AppPaths paths = PathsOf(t);
        string folder = Directory.CreateDirectory(t.Temp.File("project")).FullName;
        string first = t.Temp.Write("first.md", "1\n");
        string second = t.Temp.Write("second.md", "2\n");
        WindowViewModel w = t.App.NewWindow();
        await w.OpenFolderAsync(folder);
        DocumentTabViewModel a = (await w.OpenDocumentAsync(first, Ct)).Tab!;
        DocumentTabViewModel b = (await w.OpenDocumentAsync(second, Ct)).Tab!;
        b.ApplyEdits([new TextEdit(1, 1, 1, 1, "unsaved ")]);
        WindowViewModel torn = t.App.DetachTab(b)!;

        // Tear-off is unchanged: the new window gets the tab, not the folder; the source keeps its folder.
        Assert.Null(torn.WorkspaceRoot);
        Assert.Equal(folder, w.WorkspaceRoot, ignoreCase: true);

        using (var writer = new SessionStore(paths))
        using (var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher))
        {
            SessionFlushResult exit = await writer.ExitAsync(session.BuildSnapshot(), Ct);
            Assert.True(exit.Succeeded);
        }

        using var t2 = new TestApp();
        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        using var restoring = new SessionCoordinator(t2.App, new FakePersistence(), t2.Dispatcher);
        SessionRestoreReport report = await restoring.RestoreAsync(result, OneMonitor, Ct);

        Assert.Empty(report.Notices);
        Assert.Equal(2, t2.App.Windows.Count);
        Assert.Equal(folder, t2.App.Windows[0].WorkspaceRoot, ignoreCase: true);
        Assert.Equal(["first.md"], t2.App.Windows[0].Tabs.Select(x => x.Title));
        Assert.Null(t2.App.Windows[1].WorkspaceRoot);
        Assert.True(Assert.Single(t2.App.Windows[1].Tabs).IsDirty);
        Assert.NotSame(a, t2.App.Windows[0].Tabs[0]);
    }

    private static async Task<TextDocument> LoadAsync(string path) =>
        (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;

    private static TabRestore Tab(TabRestoreOutcome outcome, Guid? id = null) =>
        new(new SessionTab((id ?? Guid.NewGuid()).ToString("N")), outcome);

    private static WindowRestore Window(int activeTab, params TabRestore[] tabs) => new(null, tabs, activeTab);

    private static SessionRestoreResult Result(params WindowRestore[] windows) => new(null, windows, 0, [], []);
}
