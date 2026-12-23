using Folio.Core.Issues;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels.Issues;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>When the issues a document names are looked up (ADR 0880), with a source the test controls.</summary>
public sealed class IssueMarksTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeDispatcher _ui = new() { Deferred = true };
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeFolderChangeSource _changes = new();
    private readonly FakeSource _source = new();

    public IssueMarksTests()
    {
        _source.Folder = _t.Temp.File(".beads");
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        _t.App.AttachChangeMonitor(_changes);
        _t.App.AttachIssues(choice => choice == IssueIdSource.RepositoryFile ? _source : null, time: _time, dispatcher: _ui);
    }

    private static CancellationToken Ct => TestToken.Ct;

    private IssueMarksService Service => _t.App.Issues!;

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
        _changes.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text = "See p-1.\n")
    {
        string path = _t.Temp.Write(name, text);
        DocumentTabViewModel tab = (await (_t.App.MostRecentWindow ?? _t.App.NewWindow()).OpenDocumentAsync(path, Ct)).Tab!;
        await SettleAsync();
        return tab;
    }

    private async Task SettleAsync()
    {
        for (int i = 0; i < 20 && !Service.WhenIdleAsync(Ct).IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await ApplyAsync();
        }

        await Service.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    private async Task ApplyAsync()
    {
        _ui.Pump();
        while (Service.IsReading)
        {
            await Task.Delay(1, Ct);
            _ui.Pump();
        }
    }

    private static string[] Ids(DocumentTabViewModel tab) => [.. tab.Issues.Issues.Select(i => i.Id)];

    [Fact]
    public async Task Nothing_is_read_until_a_source_is_chosen_and_nothing_stays_when_it_is_turned_off()
    {
        Assert.Equal(IssueIdSource.Off, FolioSettings.Defaults.Issues.Source);
        DocumentTabViewModel first = await OpenAsync("a.md");
        Assert.Empty(_source.Reads);

        Service.Source = IssueIdSource.RepositoryFile;
        await SettleAsync();
        DocumentTabViewModel second = await OpenAsync("b.md");
        Assert.Equal(["p-1"], Ids(first));
        Assert.Equal(["p-1"], Ids(second));
        Assert.Equal("From a test", second.Issues.Source);
        Assert.Single(Service.WatchedFolders);

        Service.Source = IssueIdSource.Off;
        await SettleAsync();
        Assert.Empty(Ids(first));
        Assert.Empty(Ids(second));
        Assert.Empty(Service.WatchedFolders);
        Assert.Equal(2, _source.Reads.Count);
    }

    [Fact]
    public async Task The_setting_chooses_the_source()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _settings.Store.Update(s => s with { Issues = new IssueSettings { Source = IssueIdSource.RepositoryFile } });
        _t.Dispatcher.Pump();
        await SettleAsync();
        Assert.Equal(["p-1"], Ids(tab));
        Assert.Contains("\"repositoryfile\"", _settings.ReadFile() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_text_and_a_new_list_are_read_and_requests_are_joined()
    {
        Service.Source = IssueIdSource.RepositoryFile;
        DocumentTabViewModel tab = await OpenAsync("a.md");
        for (int i = 0; i < 5; i++)
        {
            tab.ApplyEdits([new Core.Documents.TextEdit(1, 1, 1, 1, "p-2 ")]);
        }

        await SettleAsync();
        Assert.Equal(2, _source.Reads.Count);
        Assert.Equal(["p-2", "p-1"], Ids(tab));

        _source.Known = new IssueList([new Issue("p-1", "done", IssueState.Closed)], DateTimeOffset.UnixEpoch);
        string folder = PathPolicy.Normalize(_source.Folder!);
        for (int i = 0; i < 5; i++)
        {
            _t.App.Issues!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), folder, Path.Join(folder, "issues.jsonl"), FolderEntryChangeKind.Changed, IsDirectory: false, ChildrenOnly: true));
        }

        await SettleAsync();
        Assert.Equal(3, _source.Reads.Count);
        Assert.Equal(new Issue("p-1", "done", IssueState.Closed), Assert.Single(tab.Issues.Issues));
    }

    [Fact]
    public async Task What_is_shown_is_read_again_when_the_source_says_so_and_only_while_it_is_the_source()
    {
        Service.Source = IssueIdSource.RepositoryFile;
        await OpenAsync("a.md");
        await OpenAsync("b.md");
        Assert.Equal(2, _source.Reads.Count);
        _source.RaiseChanged();
        _ui.Pump();
        await SettleAsync();
        Assert.EndsWith("b.md", _source.Reads[^1], StringComparison.Ordinal);
        Assert.Equal(3, _source.Reads.Count);

        Service.Source = IssueIdSource.Off;
        _source.RaiseChanged();
        _ui.Pump();
        await SettleAsync();
        Assert.Equal(3, _source.Reads.Count);
    }

    [Fact]
    public async Task A_list_that_cannot_be_read_now_leaves_what_is_shown()
    {
        Service.Source = IssueIdSource.RepositoryFile;
        DocumentTabViewModel tab = await OpenAsync("a.md");
        _source.Known = null;
        tab.ApplyEdits([new Core.Documents.TextEdit(1, 1, 1, 1, "x ")]);
        await SettleAsync();
        Assert.Equal(["p-1"], Ids(tab));
        Assert.Single(Service.WatchedFolders);
    }

    [Fact]
    public async Task Only_documents_with_a_rendered_page_of_text_are_read()
    {
        Service.Source = IssueIdSource.RepositoryFile;
        await OpenAsync("a.txt");
        await OpenAsync("a.csv");
        await OpenAsync("a.html");
        Assert.Empty(_source.Reads);
    }

    [Fact]
    public async Task A_closed_window_is_not_followed()
    {
        Service.Source = IssueIdSource.RepositoryFile;
        await OpenAsync("a.md");
        Service.Unfollow(_t.App.MostRecentWindow!);
        Assert.Empty(Service.WatchedFolders);
        Assert.True(Service.WhenIdleAsync(Ct).IsCompleted);
    }

    private sealed class FakeSource : IIssueSource
    {
        public event Action? Changed;

        public string? Folder { get; set; }

        public IssueList? Known { get; set; } = new([new Issue("p-1", "one", IssueState.Open), new Issue("p-2", "two", IssueState.Open)], DateTimeOffset.UnixEpoch);

        public List<string> Reads { get; } = [];

        public void RaiseChanged() => Changed?.Invoke();

        public IssueAnswer Read(string documentPath, string text)
        {
            Reads.Add(documentPath);
            return new IssueAnswer(Folder, Known is { } known ? new DocumentIssues(known.FindIn(text), "From a test") : null);
        }
    }
}
