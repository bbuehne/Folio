using Folio.Core.Ipc;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The addresses and snippets of an Inbox item (folio-zsd, ADR 0844 decision 2, amended) against a fake browser and clipboard:
/// what is listed, that Open and Copy run only on the person's command and use exactly the text shown, that they work for ended
/// sessions and assumed items, that they never touch an answer, and that rows survive an update that did not change them.
/// </summary>
public sealed class InboxPartsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly InboxViewModel _inbox = new(new FakeDispatcher());
    private readonly FakeClipboard _clipboard = new();
    private readonly RecordingLauncher _launcher = new();
    private readonly SilentPeer _peer = new();
    private IInboxSessionSink _sink = null!;

    private async Task<InboxItemViewModel> StartAsync(string title, string? body = null, string[]? options = null, string? recommend = null, bool assumed = false)
    {
        _inbox.AttachShell(_launcher, _clipboard);
        InboxAttachResult result = await ((IInboxHost)_inbox).AttachAsync(new SessionHello("s-1", "Work", @"C:\src", "test/1"), _peer, Ct);
        _sink = result.Sink!;
        var add = new SessionItemAdd("s-1", "q1", InboxItemKind.Question, title, body, options ?? [], recommend, null, InboxPriority.Medium, false);
        _sink.Receive(assumed ? add with { Status = InboxItemStatus.Assumed, Assumption = "a guess" } : add);
        return _inbox.Sessions.Single().Items.Single();
    }

    private static string[] Texts(InboxItemViewModel item) => [.. item.Parts.Select(p => p.Text)];

    [Fact]
    public async Task AnItem_ListsTheAddressesAndSnippetsOfEveryText_InOrder()
    {
        InboxItemViewModel item = await StartAsync(
            "Check https://a.example/ first", "Run `dotnet test` then read [the log](https://b.example/log).",
            options: ["Use https://c.example/x", "Skip"], recommend: "Use `dotnet build` and see https://a.example/");

        Assert.Equal(["https://a.example/", "dotnet test", "https://b.example/log", "dotnet build", "https://c.example/x"], Texts(item));
        Assert.Equal(
            [typeof(InboxAddressViewModel), typeof(InboxSnippetViewModel), typeof(InboxAddressViewModel), typeof(InboxSnippetViewModel), typeof(InboxAddressViewModel)],
            item.Parts.Select(p => p.GetType()));
        Assert.False(item.HasMoreParts);
    }

    [Fact]
    public async Task AnItemWithoutAddressesOrSnippets_HasNoParts()
    {
        InboxItemViewModel item = await StartAsync("Which port?", "Plain words.");
        Assert.Empty(item.Parts);
    }

    [Fact]
    public async Task MoreThanTheLimit_IsSaid()
    {
        string body = string.Join(' ', Enumerable.Range(0, InboxTextParts.MaxParts + 3).Select(i => $"https://e{i}.example/"));
        InboxItemViewModel item = await StartAsync("Many", body);

        Assert.Equal(InboxTextParts.MaxParts, item.Parts.Count);
        Assert.True(item.HasMoreParts);
        Assert.NotEmpty(item.MorePartsText);
    }

    [Fact]
    public async Task Open_HandsTheShownAddressToTheLauncher_Once_AndOnlyWhenCommanded()
    {
        InboxItemViewModel item = await StartAsync("Look", "Docs: HTTPS://Example.COM:443/Docs.");
        Assert.Empty(_launcher.Opened); // listing an address never opens it

        var address = Assert.IsType<InboxAddressViewModel>(Assert.Single(item.Parts));
        Assert.Equal("https://example.com/Docs", address.Text);
        Assert.Equal("Open https://example.com/Docs", address.OpenName);
        address.OpenCommand.Execute(null);

        Assert.Equal([new Uri(address.Text)], _launcher.Opened);
        Assert.Equal(address.Text, _launcher.Opened[0].AbsoluteUri);
    }

    [Fact]
    public async Task AFailedOpen_SaysSoInTheRow()
    {
        InboxItemViewModel item = await StartAsync("Look", "https://example.com/a");
        _launcher.Result = false;
        var address = (InboxAddressViewModel)item.Parts[0];

        address.OpenCommand.Execute(null);

        Assert.StartsWith("Could not open", address.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutALauncherOrClipboard_OpenAndCopySayTheyCannot()
    {
        InboxItemViewModel item = await StartAsync("Look", "https://example.com/a");
        _inbox.AttachShell(null, null);
        var address = (InboxAddressViewModel)item.Parts[0];

        address.OpenCommand.Execute(null);
        Assert.StartsWith("Could not open", address.StatusText, StringComparison.Ordinal);

        await address.CopyCommand.ExecuteAsync(null);
        Assert.Equal("Copy is not available here.", address.StatusText);
    }

    [Fact]
    public async Task Copy_PutsExactlyTheShownTextOnTheClipboard_AndSaysCopied()
    {
        InboxItemViewModel item = await StartAsync("Run", "Use `  git commit -m \"it's\"\t` now, and https://example.com/a.");

        InboxItemPartViewModel snippet = item.Parts[0];
        await snippet.CopyCommand.ExecuteAsync(null);
        Assert.Equal("  git commit -m \"it's\"\t", _clipboard.Text);
        Assert.Equal("Copied", snippet.StatusText);

        InboxItemPartViewModel address = item.Parts[1];
        await address.CopyCommand.ExecuteAsync(null);
        Assert.Equal("https://example.com/a", _clipboard.Text);
        Assert.Equal("Copy https://example.com/a", address.CopyName);
        Assert.StartsWith("Copy text: git commit", snippet.CopyName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACopyThatFails_SaysSo_WithoutTheText()
    {
        InboxItemViewModel item = await StartAsync("Run", "`secret-looking text`");
        _clipboard.TextWriteFailure = new ClipboardUnavailableException(busy: true, hresult: 0, attempts: 3, elapsed: TimeSpan.Zero, writing: true);

        await item.Parts[0].CopyCommand.ExecuteAsync(null);

        Assert.StartsWith("Could not copy.", item.Parts[0].StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", item.Parts[0].StatusText, StringComparison.Ordinal);
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task AnLongSnippet_IsCopiedWhole()
    {
        string text = string.Join('\n', Enumerable.Range(0, 400).Select(i => "line " + i));
        InboxItemViewModel item = await StartAsync("Script", "```\n" + text + "\n```");

        await item.Parts[0].CopyCommand.ExecuteAsync(null);

        Assert.Equal(text, _clipboard.Text);
        Assert.Equal(text, item.Parts[0].Text);
    }

    [Fact]
    public async Task OpenAndCopy_NeverChangeTheAnswer_TheChoicesOrTheConfirmStep_AndSendNothing()
    {
        InboxItemViewModel item = await StartAsync("Pick https://example.com/a", "Run `x`", options: ["One", "Two"], assumed: true);
        item.DraftText = "my draft";
        item.Options[1].IsChosen = true;
        item.SendAnswerCommand.Execute(null); // the confirm step is open
        Assert.True(item.IsConfirmingCorrection);

        ((InboxAddressViewModel)item.Parts[0]).OpenCommand.Execute(null);
        await item.Parts[0].CopyCommand.ExecuteAsync(null);
        await item.Parts[1].CopyCommand.ExecuteAsync(null);

        Assert.Equal("my draft", item.DraftText);
        Assert.Equal([false, true], item.Options.Select(o => o.IsChosen));
        Assert.True(item.IsConfirmingCorrection);
        Assert.Equal(InboxAnswerState.None, item.State);
        Assert.Empty(_peer.Answers);
        Assert.Empty(_peer.Reports);
    }

    [Fact]
    public async Task OnAnEndedSession_AddressesAndSnippetsStillWork()
    {
        InboxItemViewModel item = await StartAsync("Look", "https://example.com/a and `x y`");
        _sink.End(InboxSessionEnd.Bye);
        Assert.True(item.IsSessionEnded);

        ((InboxAddressViewModel)item.Parts[0]).OpenCommand.Execute(null);
        await item.Parts[1].CopyCommand.ExecuteAsync(null);

        Assert.Single(_launcher.Opened);
        Assert.Equal("x y", _clipboard.Text);
        Assert.Empty(_peer.Answers);
    }

    [Fact]
    public async Task OnAnAssumedItem_AddressesAndSnippetsWork()
    {
        InboxItemViewModel item = await StartAsync("Look", "https://example.com/a and `x y`", assumed: true);

        ((InboxAddressViewModel)item.Parts[0]).OpenCommand.Execute(null);
        await item.Parts[1].CopyCommand.ExecuteAsync(null);

        Assert.Single(_launcher.Opened);
        Assert.Equal("x y", _clipboard.Text);
        Assert.False(item.IsConfirmingCorrection);
    }

    [Fact]
    public async Task AnUpdate_KeepsTheRowsThatDidNotChange_AndChangesTheOthers()
    {
        InboxItemViewModel item = await StartAsync("Title", "See https://a.example/ and `keep`");
        InboxItemPartViewModel a = item.Parts[0];
        InboxItemPartViewModel keep = item.Parts[1];
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedEventArgs>();
        ((System.Collections.Specialized.INotifyCollectionChanged)item.Parts).CollectionChanged += (_, e) => changes.Add(e);

        // An unrelated change: no row is touched.
        _sink.Receive(new SessionItemUpdate("s-1", "q1", Priority: InboxPriority.High));
        Assert.Empty(changes);
        Assert.Same(a, item.Parts[0]);

        // A new address in front: both old rows are the same objects, at new places.
        _sink.Receive(new SessionItemUpdate("s-1", "q1", Body: "First https://z.example/ then https://a.example/ and `keep`"));
        Assert.Equal(["https://z.example/", "https://a.example/", "keep"], Texts(item));
        Assert.Same(a, item.Parts[1]);
        Assert.Same(keep, item.Parts[2]);

        // An address that is gone, another that changed.
        _sink.Receive(new SessionItemUpdate("s-1", "q1", Body: "Now https://a.example/ and `keep` and `new`"));
        Assert.Equal(["https://a.example/", "keep", "new"], Texts(item));
        Assert.Same(a, item.Parts[0]);
        Assert.Same(keep, item.Parts[1]);
    }

    [Fact]
    public async Task AnUpdateThatDoesNotChangeTheItemsPlace_LeavesTheSessionsListAlone_AndAPriorityChangeMovesItOnce()
    {
        InboxItemViewModel item = await StartAsync("Title", "Body https://a.example/");
        _sink.Receive(new SessionItemAdd("s-1", "q2", InboxItemKind.Question, "Other", null, [], null, null, InboxPriority.Low, false));
        InboxSessionViewModel session = _inbox.Sessions.Single();
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedEventArgs>();
        ((System.Collections.Specialized.INotifyCollectionChanged)session.Items).CollectionChanged += (_, e) => changes.Add(e);

        _sink.Receive(new SessionItemUpdate("s-1", "q1", Body: "Longer body https://a.example/ https://b.example/"));
        _sink.Receive(new SessionItemUpdate("s-1", "q2", Title: "Renamed"));
        Assert.Empty(changes); // the panel keeps every item's controls, and the keyboard in them

        _sink.Receive(new SessionItemUpdate("s-1", "q2", Priority: InboxPriority.High));
        Assert.Equal(["q2", "q1"], session.Items.Select(i => i.Id));
        Assert.Equal([System.Collections.Specialized.NotifyCollectionChangedAction.Move], changes.Select(c => c.Action));
        Assert.Same(item, session.Items[1]);
    }

    [Fact]
    public async Task AnUpdateOfTheOptions_UpdatesTheParts()
    {
        InboxItemViewModel item = await StartAsync("Title", options: ["Plain"]);
        Assert.Empty(item.Parts);

        _sink.Receive(new SessionItemUpdate("s-1", "q1", Options: ["Go to https://o.example/x"]));

        Assert.Equal(["https://o.example/x"], Texts(item));
    }

    [Fact]
    public async Task TextThatOnlyLooksLikeALink_IsNotOffered()
    {
        InboxItemViewModel item = await StartAsync(
            "https://a.example@evil.example", "[https://good.example/](https://evil.example/) and https://ex\u0430mple.com/ and file:///C:/x and cut https://x.example/pa\u2026");

        // The words of a markdown link and its target are each an address, each shown in full: nothing hides where one goes.
        Assert.Equal(["https://good.example/", "https://evil.example/"], Texts(item));
    }

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool Result { get; set; } = true;

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return Result;
        }
    }

    private sealed class SilentPeer : IInboxSessionPeer
    {
        public List<SessionAnswer> Answers { get; } = [];

        public List<SessionError> Reports { get; } = [];

        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken)
        {
            Answers.Add(answer);
            return Task.CompletedTask;
        }

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken)
        {
            Reports.Add(error);
            return Task.CompletedTask;
        }
    }
}
