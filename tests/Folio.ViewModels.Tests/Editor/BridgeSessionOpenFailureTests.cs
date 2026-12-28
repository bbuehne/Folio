using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Text typed into a page whose <c>doc.open</c> failed, or was not yet acknowledged, reaches Core (folio-yzu.3, ADR 0854): the
/// open is retried once, a page that still refuses is reported and locked, and save and drain never call such a page fine.
/// </summary>
public sealed class BridgeSessionOpenFailureTests : IAsyncDisposable
{
    private const string Start = "one\ntwo\n";
    private static readonly BridgeError Refusal = new() { Code = ErrorCode.Internal, Message = "an observer threw" };

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly TestOutputLogger _log = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    /// <summary>Awaited between the page's answer to the first <c>doc.open</c> and the session hearing of it.</summary>
    private Func<Task>? _beforeNotifyOpened;

    private Action<BridgeSession>? _created;

    private BridgeSession Session => _session!;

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

    [Fact]
    public async Task AFailedOpen_IsRetriedOnce_AndTextTypedIntoTheFirstModelIsKept()
    {
        // The page attached the model, let the user type, and only then answered the doc.open with an error.
        int opens = 0;
        _page.OpenError = _ => ++opens == 1 ? Refusal : null;
        _page.BeforeOpenError = _ => TypeAsync("Y");

        await ConnectAsync();

        await UntilAsync(() => Session.IsDocumentOpen && Text() == "Yone\ntwo\n" && _page.Text == "Yone\ntwo\n", "the typed text in Core and the page");
        Assert.True(await OnUi(() => Tab.IsDirty));
        Assert.Equal(2, _page.OpenPayloads.Count);
        Assert.Null(Session.OpenFailure);
        Assert.Empty(_dialogs.Errors);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)] // the retry the session makes itself
    [InlineData(2, 0)]
    public async Task DocumentOpened_IsRaisedOnce_WhenTheOpenOrItsRetrySucceeds(int refusals, int raised)
    {
        int opens = 0;
        int seen = 0;
        _page.OpenError = _ => ++opens <= refusals ? Refusal : null;
        _created = session => session.DocumentOpened += (_, _) =>
        {
            Assert.True(session.IsDocumentOpen);
            seen++;
        };

        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen || Session.OpenFailure is not null, "the open to end");

        Assert.Equal(raised, await OnUi(() => seen));
    }

    [Fact]
    public async Task DocumentOpened_IsRaisedAgain_WhenThePageIsLoadedAgainAfterACrash()
    {
        int seen = 0;
        _created = session => session.DocumentOpened += (_, _) => seen++;
        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        Assert.Equal(1, await OnUi(() => seen));

        await _page.Endpoint.NotePageGoneAsync();
        await UntilAsync(() => !Session.IsDocumentOpen, "the session to know that the page is gone");
        await _page.ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open again");
        Assert.Equal(2, await OnUi(() => seen));
    }

    [Fact]
    public async Task APageThatKeepsRefusing_IsReported_Locked_AndItsTextIsTaken()
    {
        _page.OpenError = _ => Refusal;
        int typed = 0;
        _page.BeforeOpenError = _ => Interlocked.Increment(ref typed) == 2 ? TypeAsync("Y") : Task.CompletedTask;

        await ConnectAsync();

        await UntilAsync(() => Session.OpenFailure is not null, "the failure to be reported");
        Assert.Equal(2, _page.OpenPayloads.Count); // one retry, not a loop
        Assert.Contains("an observer threw", Session.OpenFailure, StringComparison.Ordinal);
        Assert.Equal("Yone\ntwo\n", await OnUi(Text));
        await _page.WaitForAsync("doc.setOptions");
        Assert.True(_page.LastEvent(BridgeMessages.DocSetOptions)!.ReadOnly);
        Assert.Equal(TabRenderState.None, await OnUi(() => Tab.RenderState)); // not "Rendering" for ever

        // Typed before the lock reached the page: still kept.
        await TypeAsync("Z");
        await UntilAsync(() => Text() == "ZYone\ntwo\n", "the late edit in Core");

        // Saving writes what the page holds.
        bool saved = await RunUi(() => Tab.SaveAsync());
        Assert.True(saved);
        Assert.Equal("ZYone\ntwo\n", await File.ReadAllTextAsync(Tab.FilePath!, Ct));
    }

    [Fact]
    public async Task APageThatFailedToOpen_AndCannotReportItsText_FailsSaveAndDrain()
    {
        _page.OpenError = _ => Refusal;
        _page.GetTextError = Refusal;

        await ConnectAsync();
        await UntilAsync(() => Session.OpenFailure is not null, "the failure to be reported");

        Assert.False(await RunUi(() => Tab.SaveAsync()));
        Assert.Contains(_dialogs.Errors, e => e.Title.StartsWith("Could not save", StringComparison.Ordinal));
        Assert.False(await RunUi(() => Session.DrainAsync(TimeSpan.FromSeconds(2))));
    }

    [Fact]
    public async Task APageThatFailedToOpen_AndHoldsNoDocument_DoesNotBlockSaveOrDrain()
    {
        // The real page closes the document when its open throws (session.ts): nothing can have been typed there.
        _page.OpenError = _ => Refusal;
        _page.AttachOnFailedOpen = false;

        await ConnectAsync();
        await UntilAsync(() => Session.OpenFailure is not null, "the failure to be reported");

        Assert.True(await RunUi(() => Session.DrainAsync(TimeSpan.FromSeconds(2))));
        Assert.True(await RunUi(() => Tab.SaveAsync()));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task ANewPageLoadAfterAFailure_ClearsIt()
    {
        _page.OpenError = _ => Refusal;
        await ConnectAsync();
        await UntilAsync(() => Session.OpenFailure is not null, "the failure to be reported");

        _page.OpenError = null;
        await _page.ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        Assert.Null(Session.OpenFailure);
    }

    [Fact]
    public async Task AFailedReopen_IsRetriedOnce_AndTextTypedMeanwhileIsKept()
    {
        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        int opens = 0;
        _page.OpenError = _ => ++opens == 1 ? Refusal : null;
        _page.BeforeOpenError = _ => TypeAsync("Y");

        await _page.TypeOnWrongBaseAsync(5, BridgeTestPage.Edit(2, 1, 2, 1, "Z")); // out of step: the host reopens

        await UntilAsync(() => Session.IsDocumentOpen && Text() == "Yone\nZtwo\n" && _page.Text == "Yone\nZtwo\n", "both edits in Core and the page");
        Assert.Equal(3, _page.OpenPayloads.Count);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task AReopenThatOnlyRefuses_KeepsTheOldModelsText_AndNeverTakesAnOldTextOverCores()
    {
        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        _page.OpenError = _ => Refusal;
        _page.AttachOnFailedOpen = false; // the old model stays, with the text from before Core's change
        _page.ApplyEditsErrorOnce = Refusal;

        await _ui.RunAsync(() =>
        {
            Tab.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(3, 1, "core\n")]);
            return Task.CompletedTask;
        });
        await UntilAsync(() => Session.OpenFailure is not null, "the failure to be reported");
        await TypeAsync("Y"); // on the old model

        await UntilAsync(() => Text() == "Yone\ntwo\ncore\n", "Core's change and the typed text");
        Assert.True(await RunUi(() => Session.DrainAsync(TimeSpan.FromSeconds(2))));
        Assert.Equal("Yone\ntwo\ncore\n", await OnUi(Text));
    }

    [Fact]
    public async Task AnEditHandledBeforeTheOpenIsAcknowledged_IsKept_AndSaveDoesNotWaitForIt()
    {
        _page.AfterOpen = _ => TypeAsync("Y");
        _beforeNotifyOpened = async () =>
        {
            await UntilAsync(() => _page.Text.StartsWith('Y'), "the edit on the page");
            await _ui.InvokeAsync(() => { }); // the doc.changed was posted before: it is handled now
            await Task.Delay(50, Ct);
        };

        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");

        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Assert.True(await RunUi(() => Tab.SaveAsync()));
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(4), "the save waited for an edit that was dropped");
        Assert.Equal("Yone\ntwo\n", await File.ReadAllTextAsync(Tab.FilePath!, Ct));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task ASaveWhoseEditNeverArrived_TakesThePagesText_AndSaves()
    {
        _options = new BridgeSessionOptions { FlushCatchUpTimeout = TimeSpan.FromMilliseconds(200) };
        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        _page.TypeUnreported(BridgeTestPage.Edit(1, 1, 1, 1, "Y"));

        Assert.True(await RunUi(() => Tab.SaveAsync()));
        Assert.Equal("Yone\ntwo\n", await File.ReadAllTextAsync(Tab.FilePath!, Ct));
        Assert.Empty(_dialogs.Errors);
    }

    /// <summary>folio-927.9, ADR 0865: the page's process ended right after an edit.</summary>
    [Fact]
    public async Task APageThatIsGone_LeavesEveryEditInCore_AndSaveDrainAndHostEditsDoNotWaitForIt()
    {
        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");
        await TypeAsync("Y");
        await _page.Endpoint.NotePageGoneAsync();
        Session.NotifyPageStopped("It stopped several times.");

        await UntilAsync(() => Session.IsPageStopped, "the stop to be reported");
        Assert.Equal("Yone\ntwo\n", await OnUi(Text));
        Assert.True(await OnUi(() => Tab.IsDirty));
        Assert.Equal(TabRenderState.None, await OnUi(() => Tab.RenderState));

        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Assert.True(await RunUi(() => Session.DrainAsync(TimeSpan.FromSeconds(5))));
        await _ui.RunAsync(() =>
        {
            Tab.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(3, 1, "agent\n")]); // Core goes on without a page
            return Task.CompletedTask;
        });
        Assert.True(await RunUi(() => Tab.SaveAsync()));
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(4), "something waited for a page that is gone");
        Assert.Equal("Yone\ntwo\nagent\n", await File.ReadAllTextAsync(Tab.FilePath!, Ct));
        Assert.Empty(_dialogs.Errors);

        await OnUi(() =>
        {
            Session.NotifyPageRetried();
            return 0;
        });
        Assert.Null(Session.OpenFailure);
        await _page.ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen && _page.Text == "Yone\ntwo\nagent\n", "the document in the new page");
        Assert.False(Session.IsPageStopped);
    }

    [Fact]
    public async Task AnEditWhoseOpenWasNotConfirmed_IsInCore_WhenThePageIsGone()
    {
        var typed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _page.AfterOpen = async _ =>
        {
            await TypeAsync("Y");
            typed.TrySetResult();
        };
        _beforeNotifyOpened = async () =>
        {
            await typed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct); // the page's message was handed over before its process ended
            await _page.Endpoint.NotePageGoneAsync();
        };

        await ConnectAsync();
        await UntilAsync(() => Text() == "Yone\ntwo\n", "the edit in Core");
        Assert.False(Session.IsDocumentOpen);
        Assert.True(await RunUi(() => Tab.SaveAsync()));
        Assert.Equal("Yone\ntwo\n", await File.ReadAllTextAsync(Tab.FilePath!, Ct));
    }

    [Fact]
    public async Task ReadOnlyAndLanguageChangedDuringTheLoad_ReachThePage()
    {
        _beforeNotifyOpened = () => _ui.RunAsync(() =>
        {
            Tab.SetFileReadOnly(true);
            return Task.CompletedTask;
        });

        await ConnectAsync();
        await UntilAsync(() => Session.IsDocumentOpen, "the document to open");

        await _page.WaitForAsync("doc.setOptions");
        Assert.True(_page.LastEvent(BridgeMessages.DocSetOptions)!.ReadOnly);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------------

    private BridgeSessionOptions _options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Text() => LfText.Of(Tab.Document);

    private Task TypeAsync(string text) => _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, text));

    private Task UntilAsync(Func<bool> condition, string what) => _ui.RunAsync(() => TestUiThread.UntilAsync(condition, what));

    private async Task ConnectAsync()
    {
        _page.DeliverOn = _ui;
        string path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(Start), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, _log, _options);
            _created?.Invoke(_session);
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
    }

    /// <summary>What EditorWebView and EditorHostService do after each handshake.</summary>
    private async Task OpenAsync()
    {
        try
        {
            DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
            DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
            if (_beforeNotifyOpened is { } hook)
            {
                await hook();
            }

            Session.NotifyDocumentOpened(result.Version);
        }
        catch (BridgeException e)
        {
            Session.NotifyDocumentOpenFailed(e);
        }
    }

    private Task<T> OnUi<T>(Func<T> work) => RunUi(() => Task.FromResult(work()));

    private async Task<T> RunUi<T>(Func<Task<T>> work)
    {
        T? result = default;
        await _ui.RunAsync(async () => result = await work());
        return result!;
    }
}
