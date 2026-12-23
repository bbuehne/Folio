using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Issues;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Issues;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>The issues of a document over the bridge (<c>issues.marks</c>, ADR 0880).</summary>
public sealed class BridgeSessionIssuesTests : IAsyncDisposable
{
    private const string Marks = "issues.marks";

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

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

    private async Task StartAsync(DocumentIssues? issues = null)
    {
        string path = Path.Combine(_dir.Path, "notes.md");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("See p-1.\n"), TestToken.Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestToken.Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs) { Issues = issues ?? DocumentIssues.None };
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _session!.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await _session!.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        _session.NotifyDocumentOpened(result.Version);
    }

    private Task SetAsync(DocumentIssues issues) => _ui.RunAsync(() =>
    {
        _tab!.Issues = issues;
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Issues_known_before_the_page_is_ready_are_sent_once_it_is()
    {
        await StartAsync(new DocumentIssues([new Issue("p-1", "one", IssueState.InProgress)], "From a test"));
        await _page.WaitForAsync(Marks, 1);
        IssuesMarksPayload sent = _page.LastEvent(BridgeMessages.IssuesMarks)!;
        Assert.Equal("From a test", sent.Source);
        IssueInfo issue = Assert.Single(sent.Issues);
        Assert.Equal(("p-1", "one", IssueInfoState.InProgress), (issue.Id, issue.Title, issue.State));
    }

    [Fact]
    public async Task The_sources_own_word_for_a_state_goes_to_the_page()
    {
        await StartAsync(new DocumentIssues([new Issue("p-1", "one", IssueState.Other) { StateText = "In review" }], "From a test"));
        await _page.WaitForAsync(Marks, 1);
        IssueInfo issue = Assert.Single(_page.LastEvent(BridgeMessages.IssuesMarks)!.Issues);
        Assert.Equal((IssueInfoState.Other, "In review"), (issue.State, issue.StateText));
    }

    [Fact]
    public async Task A_new_set_replaces_the_old_one_and_none_clears_it()
    {
        await StartAsync();
        await SetAsync(new DocumentIssues([new Issue("p-1", "one", IssueState.Open)], "From a test"));
        await _page.WaitForAsync(Marks);
        Assert.Single(_page.LastEvent(BridgeMessages.IssuesMarks)!.Issues);
        await SetAsync(new DocumentIssues([new Issue("p-1", "one", IssueState.Open)], "From a test")); // the same: nothing to say
        await SetAsync(DocumentIssues.None);
        await _page.WaitForAsync(Marks, 2);
        Assert.Empty(_page.LastEvent(BridgeMessages.IssuesMarks)!.Issues);
        Assert.Equal(2, _page.Count(Marks));
    }
}
