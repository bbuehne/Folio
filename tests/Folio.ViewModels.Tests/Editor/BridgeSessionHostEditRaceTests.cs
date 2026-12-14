using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.ExternalChanges;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// No host edit ever discards a keystroke (folio-4mr, ADR 0510-0512). Every kind of host edit is raced by a user edit against
/// the scripted page over a real <see cref="BridgeEndpoint"/>: typed before the page applies the host edit (the page answers
/// <c>conflict</c>), typed right after it (behind the echo), and typed between a reply and a late echo. In every case the
/// keystroke ends up in Core and in the page, and the page is never rebuilt from Core (one <c>doc.open</c>).
/// </summary>
public sealed class BridgeSessionHostEditRaceTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly TestOutputLogger _log = new();
    private readonly TaskCompletionSource _typed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private ExternalChangeService? _service;
    private bool _typingHook;
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _path = "";

    private BridgeSession Session => _session!;

    private DocumentTabViewModel Tab => _tab!;

    public async ValueTask DisposeAsync()
    {
        await _ui.RunAsync(() =>
        {
            _service?.Dispose();
            _session?.Dispose();
            return Task.CompletedTask;
        });
        await _page.DisposeAsync();
        _ui.Dispose();
        _source.Dispose();
        _dir.Dispose();
    }

    private async Task StartAsync(string text, bool trackChanges = false, byte[]? bytes = null)
    {
        _page.DeliverOn = _ui; // page messages reach the host on its UI thread, as from WebView2
        _path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(_path, bytes ?? Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, _log, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            if (trackChanges)
            {
                _service = new ExternalChangeService(_source, _ui, _dialogs, _ => Task.FromResult(true), null, NullLogger.Instance, _time, null, startReader: false);
                _service.Track(_tab);
            }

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

    private TextDocument Disk(string text) => DiskContent.FromBytes(_path, Encoding.UTF8.GetBytes(text)).Document!;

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
        return done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private Task<T> OnUi<T>(Func<T> work) => OnUi(() => Task.FromResult(work()));

    /// <summary>The user types on the page and the edit reaches Core.</summary>
    private async Task TypeAndWaitAsync(long line, long column, string text)
    {
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(line, column, line, column, text));
        await InStepAsync();
    }

    /// <summary>
    /// Waits until the racing keystroke of a <see cref="TypeOnce"/> hook was made (if the test set one), then until Core has every
    /// edit the page reported and nothing is in flight. The keystroke comes first (folio-hks): Core and the page also agree for a
    /// moment after the host edit landed and before the hook types, so checking agreement alone can pass before the race the test
    /// is about has happened, and then read Core without the keystroke.
    /// </summary>
    private async Task InStepAsync()
    {
        if (_typingHook)
        {
            await _typed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == _page.Version && LfText.Of(Tab.Document) == _page.Text, "Core and the page to agree"));
    }

    /// <summary>A hook that types once (the first host edit only); <see cref="InStepAsync"/> waits until it has.</summary>
    private Func<DocApplyEditsPayload, Task> TypeOnce(long line, long column, string text)
    {
        _typingHook = true;
        int done = 0;
        return async _ =>
        {
            if (Interlocked.Exchange(ref done, 1) == 0)
            {
                await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(line, column, line, column, text));
                _typed.TrySetResult();
            }
        };
    }

    private async Task WriteOnDiskAsync(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        await File.WriteAllBytesAsync(_path, bytes, TestContext.Current.CancellationToken);
        string? previous = await OnUi(() => Tab.Document.Disk?.Sha256);
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(_path), bytes);
        await _service!.DeliverAsync(new FileChange(_time.GetUtcNow(), _path, FileChangeKind.Changed, previous, snapshot));
    }

    // ---- Revert ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Revert_AKeystrokeBeforeThePageAppliesIt_IsKept_AndTheRevertIsCancelledWithAMessage()
    {
        await StartAsync("one\ntwo\nthree\n");
        await TypeAndWaitAsync(2, 1, "X");
        _page.BeforeApplyEdits = TypeOnce(3, 1, "Y");
        _dialogs.ConfirmAnswers.Enqueue(true);

        bool reverted = await OnUi(() => Tab.RevertAsync());

        Assert.False(reverted);
        await InStepAsync();
        (string text, bool dirty) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty));
        Assert.Equal("one\nXtwo\nYthree\n", text); // the confirmed edit and the later keystroke are both kept
        Assert.True(dirty);
        Assert.Equal("one\nXtwo\nYthree\n", _page.Text);
        Assert.Contains(_dialogs.Errors, e => e.Title == "Revert cancelled");
        Assert.Equal(1, _page.Opens);
        Assert.Equal(ApplyEditsReason.Revert, Assert.Single(_page.ApplyEdits).Reason);
    }

    [Fact]
    public async Task Revert_AKeystrokeRightAfterThePageAppliedIt_IsKeptOnTopOfTheFile()
    {
        await StartAsync("one\ntwo\nthree\n");
        await TypeAndWaitAsync(2, 1, "X");
        _page.AfterApplyEdits = TypeOnce(3, 1, "Y");
        _dialogs.ConfirmAnswers.Enqueue(true);

        Assert.True(await OnUi(() => Tab.RevertAsync()));

        await InStepAsync();
        (string text, bool dirty) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty));
        Assert.Equal("one\ntwo\nYthree\n", text); // the confirmed edit is gone, the later keystroke is kept
        Assert.True(dirty);
        Assert.Equal("one\ntwo\nYthree\n", _page.Text);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task Revert_WithALateEcho_AndAKeystrokeBeforeIt_KeepsTheKeystroke()
    {
        await StartAsync("one\ntwo\nthree\n");
        await TypeAndWaitAsync(2, 1, "X");
        _page.EchoAfterReply = true;
        _page.BetweenReplyAndEcho = TypeOnce(3, 1, "Y");
        _dialogs.ConfirmAnswers.Enqueue(true);

        Assert.True(await OnUi(() => Tab.RevertAsync()));

        await InStepAsync();
        Assert.Equal("one\ntwo\nYthree\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("one\ntwo\nYthree\n", _page.Text);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task Revert_WithoutARace_GoesThroughThePage_AndKeepsTheFilesTerminators()
    {
        await StartAsync("one\r\ntwo\r\n");
        await TypeAndWaitAsync(1, 1, "X");
        _dialogs.ConfirmAnswers.Enqueue(true);

        Assert.True(await OnUi(() => Tab.RevertAsync()));

        await InStepAsync();
        (string text, bool dirty) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty));
        Assert.Equal("one\r\ntwo\r\n", text);
        Assert.False(dirty);
        Assert.Equal("one\ntwo\n", _page.Text);
        Assert.Equal(ApplyEditsReason.Revert, Assert.Single(_page.ApplyEdits).Reason);
    }

    [Fact]
    public async Task AReplacement_WhoseConfirmedTextIsNoLongerCores_IsNotSent()
    {
        await StartAsync("one\n");
        TextDocument confirmed = await OnUi(() => Tab.Document);
        await TypeAndWaitAsync(1, 1, "X"); // typed after the user confirmed
        bool committed = false;

        PageEditOutcome outcome = await OnUi(() => Session.ReplaceThroughPageAsync(
            new PageReplacement(confirmed, Disk("theirs\n"), ApplyEditsReason.Revert, false, () => committed = true, WaitWhileBusy: true),
            CancellationToken.None));

        Assert.Equal(PageEditOutcome.Overtaken, outcome);
        Assert.False(committed);
        Assert.Empty(_page.ApplyEdits);
        Assert.Equal("Xone\n", await OnUi(() => Tab.Document.Text));
    }

    // ---- Replace in Files (folio-5al, ADR 0825) ---------------------------------------------------------------------------

    [Fact]
    public async Task ReplaceInFiles_GoesThroughThePageAsOneBatch_MakesTheTabDirty_AndWritesNothing()
    {
        await StartAsync("one fox\r\ntwo fox\r\n");
        TextDocument planned = await OnUi(() => Tab.Document);
        TextDocument target = planned.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 5, 1, 8, "cat"), new Folio.Core.Documents.TextEdit(2, 5, 2, 8, "cat")]);

        PageEditOutcome outcome = await OnUi(() => Tab.ApplyReplaceInFilesAsync(planned, target));

        Assert.Equal(PageEditOutcome.Applied, outcome);
        await InStepAsync();
        DocApplyEditsPayload sent = Assert.Single(_page.ApplyEdits); // one batch: one undo step in Monaco
        Assert.Equal(ApplyEditsReason.ReplaceInFiles, sent.Reason);
        (string text, bool dirty) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty));
        Assert.Equal("one cat\r\ntwo cat\r\n", text);
        Assert.True(dirty);
        Assert.Equal("one cat\ntwo cat\n", _page.Text);
        Assert.Equal("one fox\r\ntwo fox\r\n", await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken));
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task ReplaceInFiles_AKeystrokeBeforeThePageAppliesIt_IsKept_AndTheReplaceIsOvertaken()
    {
        await StartAsync("fox\n");
        TextDocument planned = await OnUi(() => Tab.Document);
        TextDocument target = planned.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 4, "cat")]);
        _page.BeforeApplyEdits = TypeOnce(1, 1, "Y");

        PageEditOutcome outcome = await OnUi(() => Tab.ApplyReplaceInFilesAsync(planned, target));

        Assert.NotEqual(PageEditOutcome.Applied, outcome);
        await InStepAsync();
        Assert.Equal("Yfox\n", await OnUi(() => Tab.Document.Text)); // the keystroke is kept, the replace is not applied
        Assert.Equal("Yfox\n", _page.Text);
        Assert.Equal(1, _page.Opens);
    }

    // ---- Reopen with Encoding ------------------------------------------------------------------------------------------

    [Fact]
    public async Task ReopenWithEncoding_AKeystrokeBeforeThePageAppliesIt_IsKept_AndTheReopenIsCancelled()
    {
        await StartAsync("café\n");
        _page.BeforeApplyEdits = TypeOnce(1, 1, "Y");

        bool reopened = await OnUi(() => Tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252));

        Assert.False(reopened);
        await InStepAsync();
        Assert.Equal("Ycafé\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("Ycafé\n", _page.Text);
        Assert.Contains(_dialogs.Errors, e => e.Title == "Reopen with Encoding cancelled");
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task ReopenWithEncoding_AKeystrokeRightAfterThePageAppliedIt_IsKept()
    {
        await StartAsync("café\n");
        _page.AfterApplyEdits = TypeOnce(1, 1, "Y");

        Assert.True(await OnUi(() => Tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252)));

        await InStepAsync();
        (string text, TextEncodingKind encoding) = await OnUi(() => (Tab.Document.Text, Tab.Document.Encoding.Kind));
        Assert.Equal("YcafÃ©\n", text); // the file read as windows-1252, plus the keystroke
        Assert.Equal("YcafÃ©\n", _page.Text);
        Assert.Equal(TextEncodingKind.Windows1252, encoding);
    }

    // ---- Explicit Reload from the notice --------------------------------------------------------------------------------

    [Fact]
    public async Task ExplicitReload_AKeystrokeAfterTheConfirmation_IsKept_AndTheNoticeComesBackSayingSo()
    {
        await StartAsync("one\ntwo\n", trackChanges: true);
        await TypeAndWaitAsync(1, 1, "mine ");
        await WriteOnDiskAsync("one\ntwo\ntheirs\n");
        Assert.Equal(ExternalChangeKind.Diverged, await OnUi(() => Tab.ExternalChange.Notice?.Kind));

        _page.BeforeApplyEdits = TypeOnce(2, 1, "Y");
        _dialogs.ConfirmAnswers.Enqueue(true);
        await _ui.RunAsync(() => Tab.ExternalChange.ReloadCommand.ExecuteAsync(null));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.ExternalChange.Notice is not null, "the notice to come back"));

        await InStepAsync();
        (string text, ExternalChangeKind? kind, string? detail) = await OnUi(() => (Tab.Document.Text, Tab.ExternalChange.Notice?.Kind, Tab.ExternalChange.Detail));
        Assert.Equal("mine one\nYtwo\n", text);
        Assert.Equal("mine one\nYtwo\n", _page.Text);
        Assert.Equal(ExternalChangeKind.Diverged, kind);
        Assert.Equal(DocumentChangeStateMachine.ExplicitReloadOvertakenDetail, detail);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task ExplicitReload_WithoutARace_DiscardsTheConfirmedEditsThroughThePage_Highlighted()
    {
        await StartAsync("one\ntwo\n", trackChanges: true);
        await TypeAndWaitAsync(1, 1, "mine ");
        await WriteOnDiskAsync("one\ntwo\ntheirs\n");

        _dialogs.ConfirmAnswers.Enqueue(true);
        await _ui.RunAsync(() => Tab.ExternalChange.ReloadCommand.ExecuteAsync(null));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => !Tab.IsDirty, "the reload"));

        await InStepAsync();
        Assert.Equal("one\ntwo\ntheirs\n", await OnUi(() => Tab.Document.Text));
        Assert.Null(await OnUi(() => Tab.ExternalChange.Notice));
        DocApplyEditsPayload sent = Assert.Single(_page.ApplyEdits);
        Assert.Equal(ApplyEditsReason.Reload, sent.Reason);
        Assert.True(sent.Highlight);
    }

    [Fact]
    public async Task ExplicitReload_AKeystrokeRightAfterThePageAppliedIt_IsKeptOnTopOfTheDiskText()
    {
        await StartAsync("one\ntwo\n", trackChanges: true);
        await TypeAndWaitAsync(1, 1, "mine ");
        await WriteOnDiskAsync("one\ntwo\ntheirs\n");

        _page.AfterApplyEdits = TypeOnce(3, 1, "Y");
        _dialogs.ConfirmAnswers.Enqueue(true);
        await _ui.RunAsync(() => Tab.ExternalChange.ReloadCommand.ExecuteAsync(null));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _page.Text.Contains("Ytheirs", StringComparison.Ordinal), "the reload and the keystroke on the page"));

        await InStepAsync();
        Assert.Equal("one\ntwo\nYtheirs\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("one\ntwo\nYtheirs\n", _page.Text);
        Assert.True(await OnUi(() => Tab.IsDirty));
    }

    // ---- Automatic reload: the orders ADR 0347 did not cover ----------------------------------------------------------

    [Fact]
    public async Task AutomaticReload_AKeystrokeRightAfterThePageAppliedIt_IsKept()
    {
        await StartAsync("one\ntwo\n");
        _page.AfterApplyEdits = TypeOnce(1, 1, "Y");

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk("one\ntwo\nfrom the agent\n")));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        await InStepAsync();
        Assert.Equal("Yone\ntwo\nfrom the agent\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task AutomaticReload_WithALateEcho_AndAKeystrokeBeforeIt_KeepsTheKeystroke()
    {
        await StartAsync("one\ntwo\n");
        _page.EchoAfterReply = true;
        _page.BetweenReplyAndEcho = TypeOnce(1, 1, "Y");

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk("one\ntwo\nfrom the agent\n")));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        await InStepAsync();
        Assert.Equal("Yone\ntwo\nfrom the agent\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal(1, _page.Opens);
    }

    // ---- Change Line Endings (no page edit; a pure transformation) -------------------------------------------------------

    [Fact]
    public async Task ChangeLineEndings_AKeystrokeThatReachedCoreFirst_IsKept_AndNoEditIsSent()
    {
        await StartAsync("one\ntwo\n");
        await TypeAndWaitAsync(1, 1, "Y");

        Assert.True(await OnUi(() => Tab.ChangeLineEndingsAsync(LineEnding.CrLf)));

        await InStepAsync();
        Assert.Equal("Yone\r\ntwo\r\n", await OnUi(() => Tab.Document.Text));
        Assert.Empty(_page.ApplyEdits);
        Assert.Equal(EolKind.Crlf, _page.LastEvent(BridgeMessages.DocSetOptions)?.Eol);
    }

    [Fact]
    public async Task ChangeLineEndings_AKeystrokeTypedBeforeItButArrivingAfter_IsKept_WithTheNewEnding()
    {
        await StartAsync("one\ntwo\n");
        Task typed = Task.CompletedTask;
        await _ui.RunAsync(async () =>
        {
            // The page sends the keystroke (made on the LF model) while the conversion runs on the UI thread: Core converts first.
            typed = _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 4, 1, 4, "!\nnew"));
            Assert.True(await Tab.ChangeLineEndingsAsync(LineEnding.CrLf));
        });
        await typed;

        await InStepAsync();
        Assert.Equal("one!\r\nnew\r\ntwo\r\n", await OnUi(() => Tab.Document.Text)); // the typed break takes the new ending
        Assert.Equal("one!\nnew\ntwo\n", _page.Text);
        Assert.Empty(_page.ApplyEdits);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task ChangeLineEndings_WhileAnAutomaticReloadIsOnItsWay_AbandonsTheReload_AndThePageFollowsCore()
    {
        await StartAsync("one\ntwo\n");
        int converted = 0;
        _page.BeforeApplyEdits = async _ =>
        {
            if (Interlocked.Exchange(ref converted, 1) == 0)
            {
                await _ui.RunAsync(async () => Assert.True(await Tab.ChangeLineEndingsAsync(LineEnding.CrLf)));
            }
        };

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk("one\ntwo\nfrom the agent\n")));

        Assert.Equal(ReloadOutcome.BufferDirty, outcome); // the conversion is an unsaved change: the reload does not discard it
        await InStepAsync();
        Assert.Equal("one\r\ntwo\r\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("one\ntwo\n", _page.Text); // the page applied the reload, then was brought back to Core with an edit
        Assert.Equal(2, _page.ApplyEdits.Count);
        Assert.Equal(1, _page.Opens);
    }

    // ---- Core-first pushes (a change Core made on its own while the page is open) ---------------------------------------

    [Fact]
    public async Task CorePush_AKeystrokeElsewhereBeforeItLands_IsRebased_AndBothAreKept()
    {
        await StartAsync("one\ntwo\nthree\n");
        _page.BeforeApplyEdits = TypeOnce(1, 1, "Y");

        await _ui.RunAsync(() =>
        {
            Tab.ApplyReload(Disk("one\ntwo\nTHREE\n")); // Core first (no page link involved)
            return Task.CompletedTask;
        });

        await InStepAsync();
        Assert.Equal("Yone\ntwo\nTHREE\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("Yone\ntwo\nTHREE\n", _page.Text);
        Assert.Equal(2, _page.ApplyEdits.Count); // conflict, then the rest sent again on the new version
        Assert.Equal(1, _page.Opens);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task CorePush_AKeystrokeOnTheSameText_Wins_AndTheUserIsTold()
    {
        await StartAsync("one\ntwo\nthree\n");
        _page.BeforeApplyEdits = TypeOnce(3, 3, "Y");

        await _ui.RunAsync(() =>
        {
            Tab.ApplyReload(Disk("one\ntwo\nTHREE\n"));
            return Task.CompletedTask;
        });

        await InStepAsync();
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count > 0, "the message"));
        Assert.Equal("one\ntwo\nthYree\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("one\ntwo\nthYree\n", _page.Text);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task CorePush_AKeystrokeRightAfterItLanded_IsApplied()
    {
        await StartAsync("one\ntwo\nthree\n");
        _page.AfterApplyEdits = TypeOnce(3, 1, "Y");

        await _ui.RunAsync(() =>
        {
            Tab.ApplyReload(Disk("one\ntwo\nTHREE\n"));
            return Task.CompletedTask;
        });

        await InStepAsync();
        Assert.Equal("one\ntwo\nYTHREE\n", await OnUi(() => Tab.Document.Text));
        Assert.Single(_page.ApplyEdits);
        Assert.Equal(1, _page.Opens);
    }

    [Fact]
    public async Task CorePush_WithALateEcho_AndAKeystrokeBeforeIt_KeepsTheKeystroke()
    {
        await StartAsync("one\ntwo\nthree\n");
        _page.EchoAfterReply = true;
        _page.BetweenReplyAndEcho = TypeOnce(1, 1, "Y");

        await _ui.RunAsync(() =>
        {
            Tab.ApplyReload(Disk("one\ntwo\nTHREE\n"));
            return Task.CompletedTask;
        });

        await InStepAsync();
        Assert.Equal("Yone\ntwo\nTHREE\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal(1, _page.Opens);
    }
}
