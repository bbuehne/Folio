using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The page-first automatic reload (ADR 0347, folio-4mr): <see cref="BridgeSession.ApplyReloadAsync"/> against a scripted
/// page over a real <see cref="BridgeEndpoint"/>. A reload never discards a keystroke that races it.
/// </summary>
public sealed class BridgeSessionReloadTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _path = "";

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

    private async Task StartAsync(string text, string name = "doc.md")
    {
        _path = Path.Combine(_dir.Path, name);
        await File.WriteAllBytesAsync(_path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_path, cancellationToken: TestContext.Current.CancellationToken);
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

    /// <summary>The file grew by <paramref name="added"/>: its content decoded against the tab's text (ADR 0846).</summary>
    private DiskContent Grown(TextDocument baseline, string added)
    {
        byte[] bytes = [.. File.ReadAllBytes(_path), .. Encoding.UTF8.GetBytes(added)];
        var snapshot = new Folio.Core.Watching.FileContentSnapshot(Folio.Core.Text.ContentHash.Compute(bytes), bytes.Length, default, bytes);
        return DiskContent.Decode(_path, snapshot, baseline);
    }

    [Fact]
    public async Task AnAppend_SendsOnlyTheInsertionAtTheEnd_AndCoreTakesTheExactDiskDocument()
    {
        await StartAsync("one\r\ntwo\r\n");
        DiskContent grown = Grown(await OnUi(() => Tab.Document), "three\r\nfour");
        TextAppend append = Assert.IsType<TextAppend>(grown.Append);

        ReloadOutcome outcome = await OnUi(() => Session.ApplyAppendAsync(grown.Document!, append));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        DocApplyEditsPayload sent = Assert.Single(_page.ApplyEdits);
        Folio.Core.Bridge.Protocol.TextEdit edit = Assert.Single(sent.Edits);
        Assert.Equal((3, 1, 3, 1), (edit.Range.StartLine, edit.Range.StartColumn, edit.Range.EndLine, edit.Range.EndColumn));
        Assert.Equal("three\nfour", edit.Text);
        Assert.Equal(ApplyEditsReason.Reload, sent.Reason);
        Assert.True(sent.Highlight); // the appended lines are the change marks (ADR 0834)
        Assert.Null(sent.FollowEnd); // not a .log file: Follow end is off
        Assert.Equal("one\ntwo\nthree\nfour", _page.Text);
        (string text, bool dirty, string? hash) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty, Tab.Document.Disk?.Sha256));
        Assert.Equal("one\r\ntwo\r\nthree\r\nfour", text);
        Assert.False(dirty);
        Assert.Equal(grown.Disk.Sha256, hash);
    }

    [Fact]
    public async Task ALogTab_FollowsTheEnd_OnOpenAndOnEveryAppend()
    {
        await StartAsync("start\n", "app.log");
        Assert.True(await OnUi(() => Tab.FollowEnd));
        Assert.True(Assert.Single(_page.OpenPayloads).FollowEnd);
        DiskContent grown = Grown(await OnUi(() => Tab.Document), "next\n");

        Assert.Equal(ReloadOutcome.Applied, await OnUi(() => Session.ApplyAppendAsync(grown.Document!, grown.Append!)));

        Assert.True(Assert.Single(_page.ApplyEdits).FollowEnd);
    }

    [Fact]
    public async Task AnAppendFoundAgainstOtherText_FallsBackToTheLineDiff()
    {
        await StartAsync("one\n");
        DiskContent grown = Grown(await OnUi(() => Tab.Document), "two\n");
        TextDocument sameTextOtherSnapshot = Disk("one\n");
        TextAppend notOurs = grown.Append! with { Base = sameTextOtherSnapshot };

        ReloadOutcome outcome = await OnUi(() => Session.ApplyAppendAsync(grown.Document!, notOurs));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        Assert.Equal("one\ntwo\n", _page.Text);
        Assert.Equal("one\ntwo\n", await OnUi(() => Tab.Document.Text));
    }

    [Fact]
    public async Task AKeystrokeRacingAnAppend_IsKept_AndTheAppendIsAbandoned()
    {
        await StartAsync("one\n");
        DiskContent grown = Grown(await OnUi(() => Tab.Document), "from the log\n");
        _page.BeforeApplyEdits = _ => _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "typed "));

        ReloadOutcome outcome = await OnUi(() => Session.ApplyAppendAsync(grown.Document!, grown.Append!));

        Assert.Equal(ReloadOutcome.BufferDirty, outcome);
        Assert.Equal("typed one\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("typed one\n", _page.Text);
    }

    [Fact]
    public async Task CleanReload_GoesToThePageFirst_HighlightedAsAReload_ThenCoreTakesTheExactDiskDocument()
    {
        await StartAsync("# Title\r\none\r\ntwo\r\n");
        TextDocument disk = Disk("# Title\r\none\r\nTWO\r\nthree\r\n");

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(disk));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        DocApplyEditsPayload sent = Assert.Single(_page.ApplyEdits);
        Assert.Equal(ApplyEditsReason.Reload, sent.Reason);
        Assert.True(sent.Highlight);
        Assert.True(sent.KeepScroll);
        Assert.Equal("# Title\none\nTWO\nthree\n", _page.Text);
        (string text, bool dirty, string? hash) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty, Tab.Document.Disk?.Sha256));
        Assert.Equal("# Title\r\none\r\nTWO\r\nthree\r\n", text); // Core keeps the file's terminators, not the page's LF.
        Assert.False(dirty);
        Assert.Equal(disk.Disk!.Sha256, hash);
    }

    [Fact]
    public async Task AKeystrokeRacingTheReload_IsKept_AndTheReloadIsAbandoned()
    {
        await StartAsync("one\ntwo\n");
        TextDocument disk = Disk("one\ntwo\nfrom the agent\n");

        // The user types before the page gets to the reload: the page's model has moved, so it answers with a conflict.
        _page.BeforeApplyEdits = _ => _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "typed "));

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(disk));

        Assert.Equal(ReloadOutcome.BufferDirty, outcome);
        (string text, bool dirty) = await OnUi(() => (Tab.Document.Text, Tab.IsDirty));
        Assert.Equal("typed one\ntwo\n", text);
        Assert.True(dirty);
        Assert.Equal("typed one\ntwo\n", _page.Text);
        Assert.Equal(1, _page.Opens); // No reopen: nothing was lost or rebuilt.
    }

    [Fact]
    public async Task ADirtyTab_IsNotReloaded_AndNothingIsSent()
    {
        await StartAsync("one\n");
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "x"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.IsDirty, "the edit to arrive"));

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk("theirs\n")));

        Assert.Equal(ReloadOutcome.BufferDirty, outcome);
        Assert.Empty(_page.ApplyEdits);
        Assert.Equal("xone\n", await OnUi(() => Tab.Document.Text));
    }

    [Fact]
    public async Task ALineEndingOnlyReload_SendsNoEdit_AndCoreTakesTheNewTerminators()
    {
        await StartAsync("a\nb\n");

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk("a\r\nb\r\n")));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        Assert.Empty(_page.ApplyEdits);
        Assert.Equal("a\r\nb\r\n", await OnUi(() => Tab.Document.Text));
        Assert.Equal("a\nb\n", _page.Text);
    }

    [Fact]
    public async Task AVeryLargeReload_IsSentWithoutHighlight()
    {
        string big = string.Concat(Enumerable.Range(0, 70_000).Select(i => $"line {i:D10}\n"));
        Assert.True(big.Length > BridgeSession.MaxHighlightedReloadChars);
        await StartAsync(big);

        ReloadOutcome outcome = await OnUi(() => Session.ApplyReloadAsync(Disk(big + "appended\n")));

        Assert.Equal(ReloadOutcome.Applied, outcome);
        DocApplyEditsPayload sent = Assert.Single(_page.ApplyEdits);
        Assert.False(sent.Highlight);
        Assert.Equal(ApplyEditsReason.Reload, sent.Reason);

        // A large text is counted in the background and resumes on the UI thread: let it finish before teardown.
        await OnUi(async () =>
        {
            await Tab.WordCountSettled;
            return true;
        });
    }

    [Fact]
    public async Task TheSessionLinksItselfToTheTab_ForReloadsAndShowChanges()
    {
        await StartAsync("one\n");
        Assert.True(await OnUi(() => ReferenceEquals(Tab.PageLink, Session)));
        await _ui.RunAsync(() =>
        {
            Session.Dispose();
            Assert.Null(Tab.PageLink);
            return Task.CompletedTask;
        });
    }
}
