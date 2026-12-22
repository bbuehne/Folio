using Folio.Core.Links;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Links;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>A window as the Problems panel sees it: a root, the active tab's file, and a record of what was opened.</summary>
internal sealed class FakeProblemsHost : IProblemsHost
{
    private readonly FakeDialogs _dialogs = new();

    public string? Root { get; set; }

    public string? ActiveFilePath { get; set; }

    public List<string> Opened { get; } = [];

    public DocumentTabViewModel? LastTab { get; private set; }

    public Task<DocumentTabViewModel?> OpenFileAsync(string path)
    {
        Opened.Add(path);
        LastTab = DocumentTabViewModel.CreateUntitled(Opened.Count, _dialogs);
        return Task.FromResult<DocumentTabViewModel?>(LastTab);
    }
}

/// <summary>
/// The Problems panel (folio-d64.10, ADR 0845): nothing is read before it opens; rows, counts and summaries from the link index; the
/// Backlinks section following the active file; opening a row at its line; incremental updates from folder events; a new folder; the
/// limits reported; and, in a real window, the View commands, the keyboard region and the app's routing of the workspace watch.
/// </summary>
public sealed class ProblemsPanelViewModelTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeProblemsHost _host = new();
    private readonly string _root;
    private readonly ProblemsPanelViewModel _panel;

    public ProblemsPanelViewModelTests()
    {
        _root = _temp.File("ws");
        Directory.CreateDirectory(_root);
        _host.Root = _root;
        _panel = new ProblemsPanelViewModel(_host, _dispatcher) { RefreshDelay = TimeSpan.FromMilliseconds(20) };
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _panel.Dispose();
        _temp.Dispose();
    }

    private string Write(string relative, string text)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task IdleAsync()
    {
        await Task.Delay(60, Ct); // past the quiet period of a change
        await _panel.Index!.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task Nothing_is_read_until_the_panel_opens_then_problems_are_listed_with_counts_and_summaries()
    {
        Write("index.md", "# Index\n\n[guide](guide.md#setup) [gone](gone.md)\n![pic](pic.png)\n[case](GUIDE.md)\n");
        Write("guide.md", "# Guide\n");
        Assert.Null(_panel.Index);
        Assert.Empty(_panel.Problems);
        Assert.True(_panel.HasWorkspace);
        Assert.Equal("Problems", _panel.ProblemsHeader);

        _panel.Activate();
        Assert.NotNull(_panel.Index);
        await IdleAsync();

        Assert.Equal(["Missing anchor", "Broken link", "Missing image", "Note"], _panel.Problems.Select(r => r.KindText));
        Assert.Equal(3, _panel.ErrorCount);
        Assert.Equal(1, _panel.NoteCount);
        Assert.Equal("Problems (4)", _panel.ProblemsHeader);
        Assert.Equal("3 broken links in 1 file (2 Markdown and HTML files checked). 1 note.", _panel.ProblemsSummary);
        ProblemRowViewModel gone = _panel.Problems[1];
        Assert.Equal("index.md, line 3: Broken link: File not found: gone.md", gone.AccessibleName);
        Assert.Equal(("index.md", string.Empty, "Line 3"), (gone.FileName, gone.Folder, gone.LineText));
        Assert.Null(_panel.StatusText);
    }

    [Fact]
    public async Task Links_the_preview_refuses_are_notes_and_do_not_count_as_broken_links()
    {
        Write("index.md", "# Index\n\n[root](/docs/a.md) [drive](C:/x.md)\n");
        _panel.Activate();
        await IdleAsync();

        Assert.Equal(["Note", "Note"], _panel.Problems.Select(r => r.KindText));
        Assert.All(_panel.Problems, r => Assert.True(r.IsNote));
        Assert.Equal(0, _panel.ErrorCount);
        Assert.Equal(2, _panel.NoteCount);
        Assert.Equal("No broken links in 1 Markdown or HTML file. 2 notes.", _panel.ProblemsSummary);
        Assert.Contains("Folio does not open root-absolute links", _panel.Problems[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_whose_links_were_not_all_checked_is_reported_without_a_wrong_reason()
    {
        // Links nested past the scanner's bounds, not a file with many links.
        Write("nested.md", new string('[', 5_000) + "a" + string.Concat(Enumerable.Repeat("](x)", 5_000)) + "\n");
        _panel.Activate();
        await IdleAsync();

        Assert.Equal("In 1 file not every link was checked: it has more than 5,000 links, or links nested or repeated beyond what Folio follows.", _panel.StatusText);
    }

    [Fact]
    public async Task Opening_a_row_opens_the_file_at_the_link()
    {
        string index = Write("docs/index.md", "intro\n\n  see [gone](gone.md)\n");
        _panel.Activate();
        await IdleAsync();

        ProblemRowViewModel row = Assert.Single(_panel.Problems);
        Assert.Equal("docs", row.Folder);
        await row.OpenCommand.ExecuteAsync(null);
        Assert.Equal([index], _host.Opened);
        Assert.Equal(3, _host.LastTab!.PendingRevealLine);
        Assert.Equal(7, _host.LastTab.PendingRevealColumn);
    }

    [Fact]
    public async Task Backlinks_follow_the_active_file_and_say_what_they_show()
    {
        string guide = Write("guide.md", "# Guide\n");
        string index = Write("index.md", "[g](guide.md) and [g2](guide.md#guide)\n");
        Write("notes/n.md", "[up](../guide.md)\n");
        _panel.Activate();
        await IdleAsync();
        Assert.Equal("Open a saved file to see which files in the folder link to it.", _panel.BacklinksSummary);
        Assert.Empty(_panel.Backlinks);

        _host.ActiveFilePath = guide;
        _panel.OnActiveDocumentChanged();
        Assert.Equal(["index.md", "index.md", "n.md"], _panel.Backlinks.Select(b => b.FileName));
        Assert.Equal(["", "#guide", ""], _panel.Backlinks.Select(b => b.FragmentText));
        Assert.Equal("3 links from 2 files to guide.md.", _panel.BacklinksSummary);
        Assert.Equal("Backlinks (3)", _panel.BacklinksHeader);
        await _panel.Backlinks[2].OpenCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(_root, "notes", "n.md"), _host.Opened.Last());
        Assert.Equal(1, _host.LastTab!.PendingRevealLine);

        _host.ActiveFilePath = index;
        _panel.OnActiveDocumentChanged();
        Assert.Empty(_panel.Backlinks);
        Assert.Equal("No file in the folder links to index.md.", _panel.BacklinksSummary);

        _host.ActiveFilePath = _temp.File("elsewhere.md");
        _panel.OnActiveDocumentChanged();
        Assert.Equal("elsewhere.md is not in the open folder; links to it are not tracked.", _panel.BacklinksSummary);
    }

    [Fact]
    public async Task Folder_events_update_the_rows_incrementally()
    {
        string a = Write("a.md", "[b](b.md)\n");
        _panel.Activate();
        await IdleAsync();
        Assert.Single(_panel.Problems);

        string b = Write("b.md", "# B\n");
        _panel.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), b, FolderEntryChangeKind.Created, false));
        await IdleAsync();
        Assert.Empty(_panel.Problems);
        Assert.Equal("No broken links in 2 Markdown and HTML files.", _panel.ProblemsSummary);

        File.WriteAllText(a, "[b](b.md#missing)\n");
        _panel.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), a, FolderEntryChangeKind.Changed, false));
        await IdleAsync();
        Assert.Equal(1, _panel.Index!.LastUpdateDocumentsRead);
        Assert.Equal("No heading or id \"missing\" in b.md.", Assert.Single(_panel.Problems).Message);
    }

    [Fact]
    public async Task A_new_folder_replaces_the_index_and_the_limits_are_reported()
    {
        Write("a.md", "[x](x.md)\n");
        Write("b.md", "[y](y.md)\n");
        Write("c.md", "[z](z.md)\n");
        _panel.Limits = new LinkIndexLimits { MaxDocuments = 2, MaxProblems = 1 };
        _panel.Activate();
        await IdleAsync();
        LinkIndex first = _panel.Index!;
        Assert.Single(_panel.Problems);
        Assert.Equal("1 document was not checked (limit 2). 1 more problem is not shown (limit 1).", _panel.StatusText);

        string other = _temp.File("other");
        Directory.CreateDirectory(other);
        _host.Root = other;
        _panel.OnRootChanged();
        Assert.NotSame(first, _panel.Index);
        await IdleAsync();
        Assert.Empty(_panel.Problems);

        _host.Root = null;
        _panel.OnRootChanged();
        Assert.Null(_panel.Index);
        Assert.False(_panel.HasWorkspace);
        Assert.Equal("Open a folder to check the links in its Markdown and HTML files.", _panel.ProblemsSummary);
    }

    [Fact]
    public void A_new_folder_does_not_start_an_index_before_the_panel_was_ever_opened()
    {
        _panel.OnRootChanged();
        Assert.Null(_panel.Index);
        _panel.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, Path.Combine(_root, "a.md"), FolderEntryChangeKind.Created, false));
        Assert.Null(_panel.Index);
    }
}

/// <summary>The Problems panel inside a real window: commands, sections, the keyboard region, and the app routing the workspace watch to it.</summary>
public sealed class ProblemsPanelWindowTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeFolderChangeSource _source = new();
    private readonly ExternalChangeService _service;
    private readonly string _root;

    public ProblemsPanelWindowTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, null, null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    [Fact]
    public async Task The_commands_open_the_sections_the_region_is_listed_and_folder_events_reach_the_index()
    {
        File.WriteAllText(Path.Combine(_root, "a.md"), "[b](b.md)\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        await window.Workspace!.WhenIdleAsync(Ct);

        FolioCommand problems = Assert.Single(_t.App.Commands.Commands, c => c.Id == CommandIds.ViewProblems);
        Assert.Equal(("Problems", "Ctrl+Shift+M"), (problems.DisplayName, problems.DefaultGesture));
        Assert.Equal(1, _t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Shift+M" || c.ScopedGesture == "Ctrl+Shift+M"));
        FolioCommand backlinks = Assert.Single(_t.App.Commands.Commands, c => c.Id == CommandIds.ViewBacklinks);
        Assert.Null(backlinks.DefaultGesture);

        int focusRequests = 0;
        window.ProblemsPanelFocusRequested += (_, _) => focusRequests++;
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewProblems, cancellationToken: Ct);
        Assert.True(window.IsProblemsPanelOpen);
        Assert.Equal(LinksSection.Problems, window.Problems.Section);
        Assert.Equal(1, focusRequests);
        await window.Problems.Index!.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Single(window.Problems.Problems);

        await _t.App.Commands.ExecuteAsync(CommandIds.ViewBacklinks, cancellationToken: Ct); // open on the other section: switches, stays open
        Assert.True(window.IsProblemsPanelOpen);
        Assert.True(window.Problems.ShowsBacklinks);
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewBacklinks, cancellationToken: Ct); // the same section again: closes
        Assert.False(window.IsProblemsPanelOpen);
        window.ToggleProblemsPanel();
        Assert.True(window.IsProblemsPanelOpen);

        // F6 reaches the panel after the Activity panel and before the Inbox.
        window.IsActivityPanelOpen = true;
        FocusLayout layout = FocusRegions.LayoutOf(window, pageLive: false, page: null);
        Assert.True(layout.Problems);
        Assert.Equal([FocusRegion.FolderTree, FocusRegion.Activity, FocusRegion.Problems], FocusRegions.Visible(layout));
        Assert.Equal(FocusRegion.Problems, FocusRegions.Next(FocusRegions.Visible(layout), FocusRegion.Activity, forward: true));

        // The workspace watch's events reach the window's index through the app.
        string b = Path.Combine(_root, "b.md");
        File.WriteAllText(b, "# B\n");
        await _service.DeliverAsync(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), b, FolderEntryChangeKind.Created, false, Length: 4));
        await Task.Delay(600, Ct); // the index's default quiet period is 400 ms
        await window.Problems.Index!.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Empty(window.Problems.Problems);

        // A tab in front makes the Backlinks section follow it.
        await window.OpenDocumentAsync(b, Ct);
        Assert.Single(window.Problems.Backlinks);

        window.CloseFolder();
        Assert.Null(window.Problems.Index);
    }
}
