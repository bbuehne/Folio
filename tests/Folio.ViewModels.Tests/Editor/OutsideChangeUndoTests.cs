using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Undo stays free, but text from before another program's change is saved only after asking (owner decision q68, ADR 0853). The page
/// is scripted over a real bridge endpoint and names its undo positions as the real one does (Playwright <c>monaco.spec.ts</c>).
/// </summary>
public sealed class OutsideChangeUndoTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _path = "";

    private DocumentTabViewModel Tab => _tab!;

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

    private async Task StartAsync(string text)
    {
        _path = _dir.Write("doc.md", text);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_path, cancellationToken: TestToken.Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _session!.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenAsync()
    {
        DocOpenPayload payload = await _session!.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        _session.NotifyDocumentOpened(result.Version);
    }

    /// <summary>Another program writes the file and the Live tab reloads it. Returns the page version of the reloaded text.</summary>
    private async Task<long> ReloadAsync(string text)
    {
        File.WriteAllText(_path, text);
        TextDocument disk = DiskContent.FromBytes(_path, Encoding.UTF8.GetBytes(text)).Document!;
        await _ui.RunAsync(async () => Assert.Equal(ReloadOutcome.Applied, await _session!.ApplyReloadAsync(disk)));
        return _page.Version;
    }

    /// <summary>The first line's text becomes <paramref name="to"/> by typing.</summary>
    private Task TypeAsync(string from, string to) => SettleAsync(_page.TypeAsync(ChangeOrigin.User, Line(from, to)), to);

    private Task MoveAsync(ChangeOrigin origin, long state, string from, string to) => SettleAsync(_page.MoveToAsync(origin, state, Line(from, to)), to);

    private static Folio.Core.Bridge.Protocol.TextEdit Line(string from, string to) => BridgeTestPage.Edit(1, 1, 1, from.Length + 1, to);

    private async Task SettleAsync(Task sent, string line)
    {
        await sent;
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.Document.Text == line + "\n", "Core to take the edit"));
    }

    private async Task<bool> SaveAsync()
    {
        bool saved = false;
        await _ui.RunAsync(async () => saved = await Tab.SaveAsync());
        return saved;
    }

    private async Task<SaveOutcome> AutosaveAsync()
    {
        SaveOutcome outcome = default;
        await _ui.RunAsync(async () => outcome = await Tab.AutosaveAsync());
        return outcome;
    }

    private string OnDisk => File.ReadAllText(_path);

    [Fact]
    public async Task Undo_past_a_reload_makes_a_save_ask_and_autosave_wait_until_the_user_agrees_once()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");

        Assert.True(Tab.UndidOutsideChange);
        Assert.Equal(AutosaveBlock.ExternalChange, Tab.AutosaveBlock);
        Assert.True(Tab.ExternalChange.ShowsDiffersFromDisk);
        Assert.Equal(SaveOutcome.Skipped, await AutosaveAsync());
        Assert.Empty(_dialogs.Confirms);

        _dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await SaveAsync());
        Assert.Contains("before another program changed", Assert.Single(_dialogs.Confirms).Message, StringComparison.Ordinal);
        Assert.Equal("theirs\n", OnDisk);

        _dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await SaveAsync());
        Assert.Equal("one\n", OnDisk);
        Assert.False(Tab.UndidOutsideChange);
        Assert.Equal(AutosaveBlock.None, Tab.AutosaveBlock);

        await TypeAsync("one", "one more");
        Assert.Equal(SaveOutcome.Saved, await AutosaveAsync());
        Assert.Equal(2, _dialogs.Confirms.Count);
    }

    [Fact]
    public async Task Typing_after_the_undo_does_not_hide_it()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");
        await TypeAsync("one", "one and more");

        Assert.Equal(SaveOutcome.Skipped, await AutosaveAsync());
        _dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await SaveAsync());
        Assert.Equal("theirs\n", OnDisk);
    }

    [Fact]
    public async Task Redo_to_the_reloaded_text_ends_it_also_for_what_is_typed_next()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        long reloaded = await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");
        await MoveAsync(ChangeOrigin.Redo, reloaded, "one", "theirs");
        Assert.False(Tab.UndidOutsideChange);

        await TypeAsync("theirs", "theirs, edited");
        Assert.True(await SaveAsync());
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task Typing_the_reloaded_text_back_ends_it_too()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");
        await TypeAsync("one", "theirs");
        await TypeAsync("theirs", "theirs, edited");

        Assert.True(await SaveAsync());
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task A_newer_reload_ends_it_and_undo_past_that_one_asks_again()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");

        // The dirty tab gets the notice; the user chooses Reload.
        File.WriteAllText(_path, "newer\n");
        TextDocument disk = DiskContent.FromBytes(_path, "newer\n"u8.ToArray()).Document!;
        await _ui.RunAsync(async () => Assert.Equal(
            PageEditOutcome.Applied,
            await _session!.ReplaceThroughPageAsync(
                new PageReplacement(Tab.Document, disk, ApplyEditsReason.Reload, Highlight: true, () => Tab.ApplyReload(disk), WaitWhileBusy: true), CancellationToken.None)));
        long newer = _page.Version;
        Assert.False(Tab.UndidOutsideChange);
        await TypeAsync("newer", "newer, edited");
        Assert.True(await SaveAsync());
        Assert.Empty(_dialogs.Confirms);

        await MoveAsync(ChangeOrigin.Undo, newer, "newer, edited", "newer"); // before the save, but not before the reload
        Assert.False(Tab.UndidOutsideChange);
        await MoveAsync(ChangeOrigin.Undo, before, "newer", "one");
        Assert.True(Tab.UndidOutsideChange);
    }

    [Fact]
    public async Task Typing_after_a_reload_and_undoing_only_that_does_not_ask()
    {
        await StartAsync("one\n");
        long reloaded = await ReloadAsync("theirs\n");
        await TypeAsync("theirs", "theirs a");
        long first = _page.Version;
        await TypeAsync("theirs a", "theirs a b");
        await MoveAsync(ChangeOrigin.Undo, first, "theirs a b", "theirs a");

        Assert.False(Tab.UndidOutsideChange);
        Assert.True(await SaveAsync());
        await MoveAsync(ChangeOrigin.Undo, reloaded, "theirs a", "theirs"); // past Folio's own save
        Assert.True(await SaveAsync());
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task Undoing_own_edits_without_any_reload_does_not_ask()
    {
        await StartAsync("one\n");
        await TypeAsync("one", "two");
        long mine = _page.Version;
        await TypeAsync("two", "three");
        await MoveAsync(ChangeOrigin.Undo, mine, "three", "two");

        Assert.True(await SaveAsync());
        Assert.Equal("two\n", OnDisk);
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task Taking_the_older_text_back_in_What_changed_is_a_choice_and_does_not_ask()
    {
        await StartAsync("one\n");
        await ReloadAsync("theirs\n");
        await TypeAsync("theirs", "one"); // "Revert all" is an ordinary edit of the page, origin user (ADR 0354)

        Assert.False(Tab.UndidOutsideChange);
        Assert.True(await SaveAsync());
        Assert.Equal("one\n", OnDisk);
        Assert.Empty(_dialogs.Confirms);
    }

    [Fact]
    public async Task A_file_that_also_changed_on_disk_is_asked_about_once()
    {
        await StartAsync("one\n");
        long before = _page.Version;
        await ReloadAsync("theirs\n");
        await MoveAsync(ChangeOrigin.Undo, before, "theirs", "one");
        File.WriteAllText(_path, "newest\n");
        _dialogs.ConfirmAnswers.Enqueue(true);

        Assert.True(await SaveAsync());

        Assert.Equal("File changed on disk", Assert.Single(_dialogs.Confirms).Title);
        Assert.False(Tab.UndidOutsideChange);
    }

    [Fact]
    public void An_undo_position_the_page_cannot_name_counts_as_before_a_reload_only_when_there_was_one()
    {
        var u = new OutsideChangeUndo();
        u.Opened();
        u.Edited(2);
        u.Moved(version: 3, state: 3);
        Assert.False(u.IsBefore);

        u.Reloaded(4);
        u.Moved(version: 5, state: 5);
        Assert.True(u.IsBefore);
    }

    [Fact]
    public void The_answer_survives_a_reopened_page_and_ends_when_the_user_agreed()
    {
        var u = new OutsideChangeUndo();
        u.Reloaded(2);
        u.Moved(3, 1);
        u.Opened();
        Assert.True(u.IsBefore);
        u.Edited(9);
        u.Moved(10, 8);
        Assert.True(u.IsBefore);

        u.Forget();
        u.Edited(11);
        u.Moved(12, 8);
        Assert.False(u.IsBefore);
    }

    [Fact]
    public async Task A_restored_session_still_asks()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(t.Temp.Write("a.md", "theirs\n"), TestToken.Ct)).Tab!;
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 7, "one")]);
        tab.TrackOutsideUndo(u => u.Restore());
        SessionSnapshot snapshot;
        using (var coordinator = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher))
        {
            snapshot = coordinator.BuildSnapshot();
        }

        using var t2 = new TestApp();
        Folio.Core.Paths.AppPaths paths = SessionCoordinatorTests.PathsOf(t2);
        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(snapshot, TestToken.Ct);
        }

        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(TestToken.Ct);
        using var session = new SessionCoordinator(t2.App, new FakePersistence(), t2.Dispatcher);
        await session.RestoreAsync(result, [new PlacementRect(0, 0, 1920, 1040)], TestToken.Ct);
        DocumentTabViewModel restored = Assert.Single(Assert.Single(t2.App.Windows).Tabs);

        Assert.True(restored.UndidOutsideChange);
        Assert.Equal(SaveOutcome.Skipped, await restored.AutosaveAsync(TestToken.Ct));
        t2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await restored.SaveAsync(TestToken.Ct));
        Assert.Equal("theirs\n", File.ReadAllText(restored.FilePath!));
    }
}
