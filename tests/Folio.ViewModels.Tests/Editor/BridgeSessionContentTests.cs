using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// <see cref="BridgeSession"/> content policy and links (folio-7aq.5, ADR 0232-0234) against a scripted page: the policy
/// in <c>doc.open</c>, applied to the web host before the page hears of it, <c>content.policy</c> on Save As, "Load" and
/// the setting, and <c>link.open</c> through recording fakes (no browser, no shell).
/// </summary>
public sealed class BridgeSessionContentTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly RecordingLauncher _launcher = new();
    private readonly RecordingOpener _opener = new();
    private readonly RecordingTarget _target;
    private EditorHostContext? _context;
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    public BridgeSessionContentTests()
    {
        _target = new RecordingTarget(_page);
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

    private async Task StartAsync(FolioSettings? settings = null, bool untitled = false, RemoteDataFetcher? remoteData = null, string? pendingFragment = null)
    {
        string path = Path.Combine(_dir.Path, "notes", "doc.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("![a](images/a.png)\n"), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = untitled ? new DocumentTabViewModel(TextDocument.Create("![a](images/a.png)\n", DocumentEncoding.Utf8, LineEnding.Lf), _dialogs, untitledNumber: 1) : new DocumentTabViewModel(load.Document!, _dialogs);
            if (pendingFragment is not null)
            {
                _tab.RequestRevealFragment(pendingFragment); // before any page exists, like a link that just opened this tab
            }

            var commands = new CommandRegistry();
            _context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, commands, "en-US")
            {
                ExternalLauncher = _launcher,
                LinkOpener = _opener,
                RemoteData = remoteData,
            };
            _session = new BridgeSession(_tab, _context, commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint, _target);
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

    private string Folder => Path.Combine(_dir.Path, "notes");

    private string ExpectedBase(string folder) => $"https://{DocumentFolderHost.HostFor(folder)}/";

    [Fact]
    public async Task Doc_open_carries_the_folder_policy_after_the_host_applied_it()
    {
        await StartAsync();
        DocOpenPayload open = Assert.Single(_page.OpenPayloads);
        Assert.Equal(ExpectedBase(Folder), open.ContentPolicy!.ResourceBase);
        Assert.False(open.ContentPolicy.RemoteAllowed);

        // The host had the policy before the page received the doc.open that names it.
        (PreviewContentPolicy policy, int pageMessagesBefore) = Assert.Single(_target.Applied);
        Assert.Equal(DocumentFolderHost.Normalize(Folder), policy.Folder);
        Assert.True(pageMessagesBefore <= _page.Types().ToList().IndexOf("doc.open"), string.Join(", ", _page.Types()));
    }

    [Fact]
    public async Task An_untitled_document_has_no_folder()
    {
        await StartAsync(untitled: true);
        DocOpenPayload open = Assert.Single(_page.OpenPayloads);
        Assert.Null(open.ContentPolicy!.ResourceBase);
        Assert.Null(_target.Applied.Single().Policy.Folder);
    }

    [Fact]
    public async Task The_global_setting_allows_remote_content_and_follows_changes()
    {
        await StartAsync(FolioSettings.Defaults with { Markdown = FolioSettings.Defaults.Markdown with { AllowRemoteContent = true } });
        Assert.True(Assert.Single(_page.OpenPayloads).ContentPolicy!.RemoteAllowed);

        await _ui.RunAsync(() =>
        {
            _context!.UpdateSettings(FolioSettings.Defaults);
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("content.policy");
        ContentPolicyPayload changed = _page.LastEvent(BridgeMessages.ContentPolicy)!;
        Assert.Equal(Session.DocId, changed.DocId);
        Assert.False(changed.Policy.RemoteAllowed);
        Assert.False(_target.Applied.Last().Policy.RemoteAllowed);
    }

    [Fact]
    public async Task Load_allows_remote_content_for_this_tab_and_the_policy_arrives_before_the_answer()
    {
        await StartAsync();
        ContentRequestRemoteResult result = await _page.RequestAsync(BridgeMessages.ContentRequestRemote, new ContentRequestRemotePayload { DocId = Session.DocId });
        Assert.True(result.Allowed);
        await _ui.RunAsync(() =>
        {
            Assert.True(Tab.RemoteContentAllowed);
            return Task.CompletedTask;
        });

        IReadOnlyList<string> types = _page.Types();
        int policy = types.ToList().IndexOf("content.policy");
        Assert.True(policy >= 0, string.Join(", ", types));
        Assert.True(_page.LastEvent(BridgeMessages.ContentPolicy)!.Policy.RemoteAllowed);
        Assert.True(_target.Applied.Last().Policy.RemoteAllowed);
        // The web host switched before the page was told.
        Assert.True(_target.Applied.Last().PageMessagesBefore <= policy);

        await Assert.ThrowsAsync<BridgeException>(() => _page.RequestAsync(BridgeMessages.ContentRequestRemote, new ContentRequestRemotePayload { DocId = "other" }));
    }

    [Fact]
    public async Task Save_as_to_another_folder_sends_the_new_folder()
    {
        await StartAsync();
        string other = Path.Combine(_dir.Path, "elsewhere");
        Directory.CreateDirectory(other);
        _dialogs.SaveAsAnswers.Enqueue(Path.Combine(other, "moved.md"));
        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsAsync(TestContext.Current.CancellationToken)));

        await _page.WaitForAsync("content.policy");
        Assert.Equal(ExpectedBase(other), _page.LastEvent(BridgeMessages.ContentPolicy)!.Policy.ResourceBase);
        Assert.Equal(DocumentFolderHost.Normalize(other), _target.Applied.Last().Policy.Folder);
    }

    /// <summary>The page names the document to a screen reader and titles an export with it: it has to follow (folio-529q).</summary>
    [Fact]
    public async Task A_rename_and_save_as_tell_the_page_the_new_name()
    {
        await StartAsync();
        string renamed = Path.Combine(_dir.Path, "renamed.md");
        await _ui.RunAsync(() =>
        {
            File.Move(Tab.FilePath!, renamed);
            Tab.FollowMove(renamed);
            return Task.CompletedTask;
        });
        Assert.Equal(["renamed.md"], await NamesAsync(1));

        _dialogs.SaveAsAnswers.Enqueue(Path.Combine(_dir.Path, "copy.md"));
        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(["renamed.md", "copy.md"], await NamesAsync(2));
        Assert.Equal(1, _page.Count("doc.open")); // the page keeps its document

        async Task<string[]> NamesAsync(int count)
        {
            await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Names().Length >= count, "the new name"));
            return Names();
        }

        string[] Names() => [.. _page.Received.Where(e => e.Type == "doc.setOptions")
            .Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocSetOptionsPayload)!.DisplayName).OfType<string>()];
    }

    [Fact]
    public async Task External_links_go_to_the_launcher_and_nothing_else_does()
    {
        await StartAsync();
        LinkOpenResult web = await OpenLink("https://example.com/page");
        Assert.Equal(new LinkOpenResult { Opened = true, Outcome = LinkOpenOutcome.External }, web);
        LinkOpenResult mail = await OpenLink("mailto:me@example.com");
        Assert.Equal(LinkOpenOutcome.External, mail.Outcome);
        Assert.Equal(["https://example.com/page", "mailto:me@example.com"], _launcher.Opened.Select(u => u.AbsoluteUri));

        foreach (string href in new[] { "javascript:alert(1)", "file:///C:/Windows/System32/calc.exe", "ms-settings:privacy", "\\\\server\\share\\x.exe", "C:\\Windows\\notepad.exe", "#top" })
        {
            Assert.Equal(new LinkOpenResult { Opened = false, Outcome = LinkOpenOutcome.Refused }, await OpenLink(href));
        }

        Assert.Equal(2, _launcher.Opened.Count);
        Assert.Empty(_opener.Opened);
    }

    [Fact]
    public async Task A_relative_link_hands_its_decoded_fragment_to_the_opener()
    {
        await StartAsync();
        await OpenLink("../shared/intro.md#caf%C3%A9-au-lait");
        await OpenLink("../shared/intro.md");
        await OpenLink("../shared/intro.md#");
        Assert.Equal(new string?[] { "café-au-lait", null, null }, _opener.Fragments);
    }

    [Fact]
    public async Task A_requested_fragment_reaches_the_open_page_as_an_editor_action_and_is_consumed()
    {
        await StartAsync();

        await _ui.RunAsync(() =>
        {
            Tab.RequestRevealFragment("setup-1");
            return Task.CompletedTask;
        });

        await _page.WaitForAsync("editor.action");
        EditorActionPayload sent = _page.LastEvent(BridgeMessages.EditorAction)!;
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal("revealFragment:setup-1", sent.Action);
        Assert.Null(Tab.PendingRevealFragment);
    }

    [Fact]
    public async Task A_fragment_requested_before_the_page_has_the_document_is_sent_once_it_does()
    {
        await StartAsync(pendingFragment: "setup");

        await _page.WaitForAsync("editor.action");
        Assert.Equal("revealFragment:setup", _page.LastEvent(BridgeMessages.EditorAction)!.Action);
        Assert.True(_page.Types().ToList().IndexOf("editor.action") > _page.Types().ToList().IndexOf("doc.open"), string.Join(", ", _page.Types()));
        Assert.Equal(1, _page.Count("editor.action"));
        Assert.Null(Tab.PendingRevealFragment);
    }

    [Fact]
    public async Task Relative_links_open_in_Folio_resolved_against_the_document_folder()
    {
        await StartAsync();
        _opener.Outcome = LinkOpenOutcome.Document;
        LinkOpenResult result = await OpenLink("../shared/intro.md#setup");
        Assert.Equal(new LinkOpenResult { Opened = true, Outcome = LinkOpenOutcome.Document }, result);
        (DocumentTabViewModel from, string path) = Assert.Single(_opener.Opened);
        Assert.Same(Tab, from);
        Assert.Equal(Path.Combine(_dir.Path, "shared", "intro.md"), path);
        Assert.Empty(_launcher.Opened);

        _opener.Outcome = LinkOpenOutcome.NotFound;
        Assert.Equal(new LinkOpenResult { Opened = false, Outcome = LinkOpenOutcome.NotFound }, await OpenLink("missing.md"));
    }

    [Fact]
    public async Task Relative_links_of_an_untitled_document_are_refused()
    {
        await StartAsync(untitled: true);
        Assert.Equal(LinkOpenOutcome.Refused, (await OpenLink("other.md")).Outcome);
        Assert.Empty(_opener.Opened);
    }

    [Fact]
    public async Task A_link_for_another_document_is_an_error()
    {
        await StartAsync();
        await Assert.ThrowsAsync<BridgeException>(() => _page.RequestAsync(BridgeMessages.LinkOpen, new LinkOpenPayload { DocId = "other", Href = "https://example.com/" }));
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task Chart_data_is_read_from_the_document_folder_only()
    {
        await StartAsync();
        Directory.CreateDirectory(Path.Combine(Folder, "data"));
        await File.WriteAllTextAsync(Path.Combine(Folder, "data", "cars.csv"), "a,b\n1,2\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_dir.Path, "outside.csv"), "secret", TestContext.Current.CancellationToken);

        Assert.Equal("a,b\n1,2\n", (await ReadData("data/cars.csv")).Text);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("../outside.csv")).Code);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("%2e%2e/outside.csv")).Code);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails(Path.Combine(_dir.Path, "outside.csv"))).Code);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("file:///" + Path.Combine(_dir.Path, "outside.csv").Replace('\\', '/'))).Code);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("doc.md")).Code);
        BridgeException missing = await ReadDataFails("data/missing.csv");
        Assert.Equal(ErrorCode.NotFound, missing.Code);
        Assert.Contains("no such file", missing.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorCode.NotFound, (await Assert.ThrowsAsync<BridgeException>(() =>
            _page.RequestAsync(BridgeMessages.ContentReadData, new ContentReadDataPayload { DocId = "other", Url = "data/cars.csv" }))).Code);
    }

    [Fact]
    public async Task Chart_data_of_an_untitled_document_is_refused()
    {
        await StartAsync(untitled: true);
        BridgeException e = await ReadDataFails("data/cars.csv");
        Assert.Equal(ErrorCode.Forbidden, e.Code);
        Assert.Contains("save the document", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_chart_data_is_refused_unless_remote_content_is_allowed_and_never_from_a_local_address()
    {
        using var fetcher = new RemoteDataFetcher();
        await StartAsync(remoteData: fetcher);
        BridgeException blocked = await ReadDataFails("https://example.com/data.csv");
        Assert.Equal(ErrorCode.Forbidden, blocked.Code);
        Assert.Contains("remote content is blocked", blocked.Message, StringComparison.Ordinal);

        await _page.RequestAsync(BridgeMessages.ContentRequestRemote, new ContentRequestRemotePayload { DocId = Session.DocId });
        // Allowed now, but a loopback address is never fetched (no request leaves the machine in this test).
        BridgeException local = await ReadDataFails("http://127.0.0.1:9/data.csv");
        Assert.Equal(ErrorCode.Forbidden, local.Code);
        Assert.Contains("not a public address", local.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("https://app.folio.invalid/x.csv")).Code);
    }

    [Fact]
    public async Task Remote_chart_data_is_refused_when_the_shell_gave_no_fetcher()
    {
        await StartAsync(FolioSettings.Defaults with { Markdown = FolioSettings.Defaults.Markdown with { AllowRemoteContent = true } });
        Assert.Equal(ErrorCode.Forbidden, (await ReadDataFails("https://example.com/data.csv")).Code);
    }

    private Task<ContentReadDataResult> ReadData(string url) =>
        _page.RequestAsync(BridgeMessages.ContentReadData, new ContentReadDataPayload { DocId = Session.DocId, Url = url });

    private Task<BridgeException> ReadDataFails(string url) => Assert.ThrowsAsync<BridgeException>(() => ReadData(url));

    private Task<LinkOpenResult> OpenLink(string href) =>
        _page.RequestAsync(BridgeMessages.LinkOpen, new LinkOpenPayload { DocId = Session.DocId, Href = href });

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public ConcurrentQueue<Uri> Opened { get; } = new();

        public bool TryOpen(Uri uri)
        {
            Opened.Enqueue(uri);
            return true;
        }
    }

    private sealed class RecordingOpener : IDocumentLinkOpener
    {
        public LinkOpenOutcome Outcome { get; set; } = LinkOpenOutcome.Document;

        public List<(DocumentTabViewModel From, string Path)> Opened { get; } = [];

        public List<string?> Fragments { get; } = [];

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path, string? fragment)
        {
            Fragments.Add(fragment);
            return OpenLinkedDocumentAsync(from, path);
        }

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path)
        {
            Opened.Add((from, path));
            return Task.FromResult(Outcome);
        }
    }

    /// <summary>Records each policy with the number of host messages the page had received at that moment.</summary>
    private sealed class RecordingTarget(BridgeTestPage page) : IContentPolicyTarget
    {
        private readonly ConcurrentQueue<(PreviewContentPolicy Policy, int PageMessagesBefore)> _applied = new();

        public IReadOnlyList<(PreviewContentPolicy Policy, int PageMessagesBefore)> Applied => [.. _applied];

        public async Task ApplyContentPolicyAsync(PreviewContentPolicy policy)
        {
            await Task.Yield(); // like the WebView2 thread hop
            _applied.Enqueue((policy, page.Types().Count));
        }
    }
}
