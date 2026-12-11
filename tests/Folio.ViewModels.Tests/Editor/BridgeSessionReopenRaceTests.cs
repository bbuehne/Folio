using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// A keystroke is never lost while the page is reopened from Core after a fault (folio-ea2, ADR 0513). Each reopen cause is forced
/// against the scripted page over a real <see cref="BridgeEndpoint"/> with a keystroke in flight at each point of the reopen:
/// before the fault reaches the host, while the host reads the page's text (<c>doc.getText</c>), on the old model while the
/// <c>doc.open</c> is on its way, and on the new model right after it. The keystroke ends up in Core and in the page.
/// </summary>
public sealed class BridgeSessionReopenRaceTests : IAsyncDisposable
{
    private const string Start = "one\ntwo\nthree\n";

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly TestOutputLogger _log = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _path = "";

    /// <summary>What makes the host reopen the page from Core (ADR 0510, 0512).</summary>
    public enum Cause
    {
        /// <summary>The page answers a Core-first <c>doc.applyEdits</c> with <c>bad_request</c>.</summary>
        BadRequest,

        /// <summary>A Core-first <c>doc.applyEdits</c> fails (the request ends in an error other than a conflict).</summary>
        FailedRequest,

        /// <summary>A host echo arrives whose base version is not Core's.</summary>
        UnexpectedEcho,

        /// <summary>A user <c>doc.changed</c> arrives whose base version is not Core's (the keystroke that triggers the reopen).</summary>
        WrongBase,
    }

    /// <summary>When the user's keystroke is made, relative to the reopen.</summary>
    public enum When
    {
        /// <summary>Before the fault reaches the host.</summary>
        Before,

        /// <summary>When the page receives <c>doc.getText</c>, before it reads its model.</summary>
        WhileReading,

        /// <summary>On the old model, when the page receives the <c>doc.open</c> and before it replaces the model.</summary>
        WhileOpening,

        /// <summary>On the new model, right after the page answered the <c>doc.open</c>.</summary>
        AfterOpening,
    }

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

    [Theory]
    [InlineData(Cause.BadRequest, When.Before)]
    [InlineData(Cause.BadRequest, When.WhileReading)]
    [InlineData(Cause.BadRequest, When.WhileOpening)]
    [InlineData(Cause.BadRequest, When.AfterOpening)]
    [InlineData(Cause.FailedRequest, When.Before)]
    [InlineData(Cause.FailedRequest, When.WhileReading)]
    [InlineData(Cause.FailedRequest, When.WhileOpening)]
    [InlineData(Cause.FailedRequest, When.AfterOpening)]
    [InlineData(Cause.UnexpectedEcho, When.Before)]
    [InlineData(Cause.UnexpectedEcho, When.WhileReading)]
    [InlineData(Cause.UnexpectedEcho, When.WhileOpening)]
    [InlineData(Cause.UnexpectedEcho, When.AfterOpening)]
    [InlineData(Cause.WrongBase, When.Before)]
    [InlineData(Cause.WrongBase, When.WhileReading)]
    [InlineData(Cause.WrongBase, When.WhileOpening)]
    [InlineData(Cause.WrongBase, When.AfterOpening)]
    public async Task AKeystrokeAroundAReopen_EndsUpInCoreAndInThePage(Cause cause, When when)
    {
        await StartAsync(Start);
        string expected = "Y" + cause switch
        {
            Cause.BadRequest or Cause.FailedRequest => "one\ntwo\nTHREE\n", // the Core-first change is kept too
            Cause.WrongBase => "one\nZtwo\nthree\n", // the keystroke that triggered the reopen is kept too
            _ => Start,
        };
        Func<Task> type = Once(() => _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "Y")));
        switch (when)
        {
            case When.Before when cause is Cause.BadRequest or Cause.FailedRequest:
                _page.BeforeApplyEdits = _ => type(); // typed while the Core-first edit is on its way, before the page refuses it
                break;
            case When.Before:
                await type();
                break;
            case When.WhileReading:
                _page.BeforeGetText = type;
                break;
            case When.WhileOpening:
                _page.BeforeOpen = _ => type();
                break;
            case When.AfterOpening:
                _page.AfterOpen = _ => type();
                break;
        }

        await TriggerAsync(cause);

        await _page.WaitForAsync("doc.open", 2);
        await InStepAtAsync(expected);
        Assert.Equal(expected, await OnUi(() => Tab.Document.Text));
        Assert.Equal(expected, _page.Text);
        Assert.True(await OnUi(() => Tab.IsDirty));
        Assert.Equal(2, _page.Opens); // one reopen
        Assert.Equal(1, _page.Count("doc.getText")); // the page's text was read before it was replaced
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task AKeystrokeThatDidNotFit_OnTheTextACoreFirstChangeReplaced_IsKept_TheEditorWins_AndTheUserIsTold()
    {
        await StartAsync(Start);
        // Core changes line 3; before the page sees that, the user types into line 3 and the page reports it on a wrong base.
        _page.BeforeApplyEdits = Once<DocApplyEditsPayload>(_ => _page.TypeOnWrongBaseAsync(5, BridgeTestPage.Edit(3, 3, 3, 3, "Y")));

        await PushFromCoreAsync();

        await _page.WaitForAsync("doc.open", 2);
        await InStepAtAsync("one\ntwo\nthYree\n");
        Assert.Equal("one\ntwo\nthYree\n", await OnUi(() => Tab.Document.Text));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count > 0, "the message"));
        Assert.Contains(_dialogs.Errors, e => e.Title.EndsWith("was kept", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APageThatCannotReportItsText_IsReloadedFromCore_AndTheUserIsToldTypingMayBeMissing()
    {
        // The one case a fold cannot happen: the page does not answer doc.getText, so its text is unknown. Not silent.
        await StartAsync(Start);
        _page.GetTextError = new BridgeError { Code = ErrorCode.Internal, Message = "the page could not read its model" };

        await _page.TypeOnWrongBaseAsync(5, BridgeTestPage.Edit(2, 1, 2, 1, "Z"));

        await _page.WaitForAsync("doc.open", 2);
        await InStepAtAsync(Start);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _dialogs.Errors.Count > 0, "the message"));
        Assert.Contains(_dialogs.Errors, e => e.Title.Contains("may be missing", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(When.WhileReading)]
    [InlineData(When.WhileOpening)]
    [InlineData(When.AfterOpening)]
    public async Task AfterAPageError_CoresTextIsShownAgain_AndAKeystrokeMadeMeanwhileIsKept(When when)
    {
        await StartAsync("core text\n");
        _page.ChangeSilently("page text\n"); // the page's model changed without an event (ADR 0120): not user input
        Func<Task> type = Once(() => _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "Y")));
        switch (when)
        {
            case When.WhileReading:
                _page.BeforeGetText = type;
                break;
            case When.WhileOpening:
                _page.BeforeOpen = _ => type();
                break;
            default:
                _page.AfterOpen = _ => type();
                break;
        }

        await _page.SendEventAsync(BridgeMessages.ErrorReport, new ErrorReportPayload { Message = "isEolChange", Source = ErrorSource.Error });

        await _page.WaitForAsync("doc.open", 2);
        await InStepAtAsync("Ycore text\n");
        Assert.Equal("Ycore text\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("Ycore text\n", _page.Text);
        Assert.Empty(_dialogs.Errors);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------------

    private async Task TriggerAsync(Cause cause)
    {
        switch (cause)
        {
            case Cause.BadRequest:
                _page.ApplyEditsErrorOnce = new BridgeError { Code = ErrorCode.BadRequest, Message = "edit range out of bounds" };
                await PushFromCoreAsync();
                break;
            case Cause.FailedRequest:
                _page.ApplyEditsErrorOnce = new BridgeError { Code = ErrorCode.Internal, Message = "the page failed" };
                await PushFromCoreAsync();
                break;
            case Cause.UnexpectedEcho:
                long version = _page.Version;
                await _page.SendEventAsync(BridgeMessages.DocChanged, new DocChangedPayload
                {
                    DocId = Session.DocId, BaseVersion = version + 5, Version = version + 6, AltVersionId = version + 6,
                    Changes = [BridgeTestPage.Edit(1, 1, 1, 1, "")], Origin = ChangeOrigin.Host,
                });
                break;
            case Cause.WrongBase:
                await _page.TypeOnWrongBaseAsync(5, BridgeTestPage.Edit(2, 1, 2, 1, "Z"));
                break;
        }
    }

    /// <summary>Core changes line 3 on its own (a reload with no page link involved); the session pushes it to the page.</summary>
    private Task PushFromCoreAsync() => _ui.RunAsync(() =>
    {
        Tab.ApplyReload(DiskContent.FromBytes(_path, Encoding.UTF8.GetBytes("one\ntwo\nTHREE\n")).Document!);
        return Task.CompletedTask;
    });

    private async Task StartAsync(string text)
    {
        _page.DeliverOn = _ui; // page messages reach the host on its UI thread, as from WebView2
        _path = Path.Combine(_dir.Path, "doc.md");
        await File.WriteAllBytesAsync(_path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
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

    /// <summary>Waits until Core and the page both hold <paramref name="lf"/> at the same version, the page is open and nothing is in flight.</summary>
    private Task InStepAtAsync(string lf) => _ui.RunAsync(() => TestUiThread.UntilAsync(
        () => Session.IsDocumentOpen && _page.Text == lf && LfText.Of(Tab.Document) == lf && Session.Version == _page.Version,
        $"Core and the page to hold {lf.Replace("\n", "\\n", StringComparison.Ordinal)}"));

    private Task<T> OnUi<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _ui.RunAsync(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }

            return Task.CompletedTask;
        });
        return done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>A hook that acts the first time only.</summary>
    private static Func<Task> Once(Func<Task> action)
    {
        int done = 0;
        return () => Interlocked.Exchange(ref done, 1) == 0 ? action() : Task.CompletedTask;
    }

    private static Func<T, Task> Once<T>(Func<T, Task> action)
    {
        int done = 0;
        return arg => Interlocked.Exchange(ref done, 1) == 0 ? action(arg) : Task.CompletedTask;
    }
}
