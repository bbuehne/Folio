using System.Text;
using Folio.Core.Search;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Search;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Replace in Files in the Find in Files panel (folio-5al, ADR 0825) on real windows, tabs and the real Core engine over temp
/// folders: the preview and its ticks, the write, open tabs changed in their buffers, stale files, the summary and Undo.
/// </summary>
public sealed class ReplaceInFilesViewModelTests : IDisposable
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    private readonly TestApp _t = new();
    private readonly string _root;
    private readonly ReplaceUndoStore _undo;

    public ReplaceInFilesViewModelTests()
    {
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
        _undo = new ReplaceUndoStore(_t.Temp.File("appdata/Cache/ReplaceInFiles"));
        _t.App.AttachReplaceUndoStore(_undo);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _undo.Dispose();
    }

    private string Write(string relative, string text)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
        return path;
    }

    private string Read(string path) => Encoding.UTF8.GetString(File.ReadAllBytes(path));

    /// <summary>A window on the folder whose panel has searched for <paramref name="query"/> and shows the results.</summary>
    private async Task<(WindowViewModel Window, FindInFilesViewModel Panel)> SearchAsync(string query, bool regex = false)
    {
        WindowViewModel window = _t.App.Windows.Count > 0 ? _t.App.Windows[0] : _t.App.NewWindow();
        if (window.WorkspaceRoot is null)
        {
            await window.OpenFolderAsync(_root);
        }

        FindInFilesViewModel vm = window.FindInFiles;
        _t.Dispatcher.Deferred = true;
        vm.IsRegex = regex;
        vm.OpenReplace(query);
        vm.SearchNow();
        await PumpUntilAsync(() => vm.WhenIdle.IsCompleted && !vm.IsSearching && vm.LastSummary is not null, "the search");
        _t.Dispatcher.Deferred = false;
        return (window, vm);
    }

    private async Task PumpUntilAsync(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + Bound;
        while (true)
        {
            _t.Dispatcher.Pump();
            if (condition())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(5, Ct);
        }
    }

    private static async Task PreviewAsync(FindInFilesViewModel vm, string replacement)
    {
        vm.ReplaceText = replacement;
        Assert.True(vm.CanPreviewReplace);
        await vm.PreviewReplaceAsync().WaitAsync(Bound, Ct);
        Assert.Equal(ReplaceStage.Preview, vm.Replace.Stage);
    }

    [Fact]
    public async Task The_preview_lists_every_replacement_ticked_with_totals_and_writes_nothing()
    {
        string a = Write("a.md", "one fox\ntwo fox\n");
        string b = Write("docs/b.md", "a fox\r\n");
        Write("c.md", "no match\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");

        await PreviewAsync(vm, "cat");

        ReplaceInFilesViewModel r = vm.Replace;
        Assert.Equal(["a.md", "docs/b.md"], r.PreviewFiles.Select(f => f.RelativePath));
        Assert.Equal("3 replacements in 2 files", r.TotalsText);
        Assert.True(r.CanApply);
        Assert.All(r.PreviewFiles, f => Assert.True(f.IsChecked));
        ReplacePreviewMatchViewModel first = r.PreviewFiles[0].Matches[0];
        Assert.Equal((1, "one ", "fox", "cat", ""), (first.Line, first.Prefix, first.Removed, first.Inserted, first.Suffix));
        Assert.Equal("a.md, line 1: one fox becomes one cat", first.Name);
        Assert.Equal("a.md, 2 replacements", r.PreviewFiles[0].Name);
        Assert.Equal(FindInFilesRowKind.File, r.PreviewFiles[0].Kind);
        Assert.Equal("one fox\ntwo fox\n", Read(a)); // nothing written by the preview
        Assert.Equal("a fox\r\n", Read(b));
        Assert.False(vm.CanPreviewReplace); // one replace at a time
    }

    [Fact]
    public async Task A_link_out_of_the_folder_says_where_it_leads_and_is_changed_only_when_ticked()
    {
        string outside = _t.Temp.Write("elsewhere/real.md", "a fox\n");
        string inside = Write("inside.md", "b fox\n");
        Link("out.md", outside);
        Link("docs/in.md", inside);
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        ReplaceInFilesViewModel r = vm.Replace;
        Assert.Equal(["docs/in.md", "inside.md", "out.md"], r.PreviewFiles.Select(f => f.RelativePath));
        ReplacePreviewFileViewModel link = r.PreviewFiles[2];
        Assert.Equal(false, link.IsChecked);
        Assert.False(link.Matches[0].IsChecked);
        Assert.True(link.CanReplace);
        Assert.EndsWith(Path.Combine("elsewhere", "real.md"), link.LinkTarget, StringComparison.Ordinal);
        Assert.Equal($"a link to {link.LinkTarget}, outside this folder", link.Note);
        Assert.Equal($"out.md, 1 replacement, {link.Note}", link.Name);
        Assert.EndsWith(" 1 file is a link to a place outside this folder, and not ticked.", r.Note, StringComparison.Ordinal);
        Assert.Equal("2 replacements in 2 files", r.TotalsText);
        Assert.All(r.PreviewFiles.Take(2), f => Assert.Equal((true, string.Empty), (f.IsChecked, f.Note)));

        r.PreviewFiles[0].IsChecked = false; // the same file as inside.md
        link.IsChecked = true;
        Assert.Equal("a fox\n", Read(outside));
        await r.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal("a cat\n", Read(outside));
        Assert.Equal("b cat\n", Read(inside));
        Assert.NotNull(new FileInfo(Path.Combine(_root, "out.md")).LinkTarget); // still a link
    }

    private void Link(string relative, string target)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            File.CreateSymbolicLink(path, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Creating symlinks needs Developer Mode or elevation here: " + ex.Message);
        }
    }

    [Fact]
    public async Task Ticking_updates_the_file_box_and_the_totals_and_only_ticked_matches_are_written()
    {
        string a = Write("a.md", "one fox\ntwo fox\nthree fox\n");
        string b = Write("b.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");
        ReplaceInFilesViewModel r = vm.Replace;
        ReplacePreviewFileViewModel fileA = r.PreviewFiles[0];

        fileA.Matches[1].IsChecked = false;
        Assert.Null(fileA.IsChecked); // some ticked
        Assert.Equal("3 replacements in 2 files", r.TotalsText);
        r.PreviewFiles[1].IsChecked = false;
        Assert.Equal(false, r.PreviewFiles[1].IsChecked);
        Assert.Equal("2 replacements in 1 file", r.TotalsText);
        ReplaceInFilesViewModel.Toggle(fileA.Matches[1]); // Space on a match
        Assert.Equal(true, fileA.IsChecked);
        ReplaceInFilesViewModel.Toggle(fileA); // Space on a file
        Assert.Equal(false, fileA.IsChecked);
        Assert.False(r.CanApply);
        Assert.Equal("0 replacements in 0 files", r.TotalsText);
        fileA.IsChecked = true;
        fileA.Matches[2].IsChecked = false;

        await r.ApplyAsync().WaitAsync(Bound, Ct);

        Assert.Equal(ReplaceStage.Summary, r.Stage);
        Assert.Equal("one cat\ntwo cat\nthree fox\n", Read(a));
        Assert.Equal("fox\n", Read(b));
        Assert.Equal("Replaced 2 matches in 1 file. 1 file was unticked and left alone.", r.SummaryText);
        ReplaceSummaryItem item = Assert.Single(r.Summary);
        Assert.Equal((FileReplaceResult.Replaced, 2, "a.md"), (item.Result, item.Replacements, item.RelativePath));
        Assert.Equal("a.md: Changed. 2 replacements", item.Name);
    }

    [Fact]
    public async Task A_long_line_shows_only_the_last_words_before_the_change_but_its_name_keeps_more()
    {
        Write("a.md", "    " + string.Join(' ', Enumerable.Repeat("lorem", 12)) + " fox tail\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        ReplacePreviewMatchViewModel match = Assert.Single(vm.Replace.PreviewFiles[0].Matches);
        Assert.StartsWith("…lorem", match.ShownPrefix, StringComparison.Ordinal); // from a word start, the change stays in view
        Assert.EndsWith("lorem ", match.ShownPrefix, StringComparison.Ordinal);
        Assert.InRange(match.ShownPrefix.Length, 2, FindInFilesMatchViewModel.KeptContextBefore + 1);
        Assert.Contains("lorem lorem lorem lorem lorem lorem fox", match.Name, StringComparison.Ordinal);
        Assert.Equal((" tail", "fox", "cat"), (match.Suffix, match.Removed, match.Inserted));
        Assert.Equal((" tail", "fox", "cat"), (match.ShownSuffix, match.ShownRemoved, match.ShownInserted));
    }

    [Fact]
    public async Task The_tooltip_and_accessible_text_hold_the_whole_line_before_and_after_while_the_row_shows_a_window()
    {
        string line = "start " + string.Join(' ', Enumerable.Repeat("lorem", 6)) + " fox " + new string('z', 70);
        Write("a.md", line + "\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        ReplacePreviewMatchViewModel match = Assert.Single(vm.Replace.PreviewFiles[0].Matches);
        string before = match.Edit.Preview.Before;
        string after = match.Edit.Preview.After;
        Assert.Contains(before, match.Name, StringComparison.Ordinal);
        Assert.Contains(after, match.Name, StringComparison.Ordinal);
        Assert.Contains("Before: " + before, match.Tooltip, StringComparison.Ordinal);
        Assert.Contains("After:  " + after, match.Tooltip, StringComparison.Ordinal);
        Assert.True(match.ShownPrefix.Length + match.ShownSuffix.Length < before.Length);
        Assert.Equal(("fox", "cat"), (match.ShownRemoved, match.ShownInserted));
    }

    [Fact]
    public async Task Regex_groups_follow_the_find_options()
    {
        string a = Write("a.md", "v1.2 and V3.4\n");
        (_, FindInFilesViewModel vm) = await SearchAsync(@"v(\d)\.(\d)", regex: true);
        await PreviewAsync(vm, "version $1-$2");

        Assert.Equal(["version 1-2", "version 3-4"], vm.Replace.PreviewFiles[0].Matches.Select(m => m.Inserted));
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal("version 1-2 and version 3-4\n", Read(a));
    }

    [Fact]
    public async Task An_open_tab_is_changed_in_its_buffer_as_an_edit_and_the_file_on_disk_is_not()
    {
        string a = Write("a.md", "fox in a tab\n");
        string b = Write("b.md", "fox on disk\n");
        (WindowViewModel window, FindInFilesViewModel vm) = await SearchAsync("fox");
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(a, Ct)).Tab!;
        Assert.False(tab.IsDirty);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        await PreviewAsync(vm, "cat");
        ReplacePreviewFileViewModel inTab = vm.Replace.PreviewFiles.Single(f => f.RelativePath == "a.md");
        Assert.True(inTab.IsOpenInTab);
        Assert.Equal("a.md, 1 replacement, open in a tab", inTab.Name);
        Assert.Contains("open in a tab", vm.Replace.Note, StringComparison.Ordinal);
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);

        Assert.Equal("cat in a tab\n", tab.Document.Text);
        Assert.True(tab.IsDirty); // saved as usual
        Assert.Equal([DocumentChangeCause.Edited], causes); // one edit
        Assert.Equal("fox in a tab\n", Read(a)); // not written
        Assert.Equal("cat on disk\n", Read(b));
        ReplaceSummaryItem tabItem = vm.Replace.Summary.Single(s => s.RelativePath == "a.md");
        Assert.True(tabItem.InTab);
        Assert.Contains("Ctrl+Z", tabItem.Detail, StringComparison.Ordinal);
        Assert.Equal("Replaced 2 matches in 2 files (1 open tab, not saved yet).", vm.Replace.SummaryText);
        Assert.True(vm.Replace.CanUndo); // b.md on disk

        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);
        Assert.Equal("fox on disk\n", Read(b));
        Assert.Equal("cat in a tab\n", tab.Document.Text); // the tab keeps its change; Ctrl+Z in the tab undoes it
    }

    [Fact]
    public async Task A_tab_edited_after_the_preview_is_left_alone()
    {
        string a = Write("a.md", "fox\n");
        (WindowViewModel window, FindInFilesViewModel vm) = await SearchAsync("fox");
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(a, Ct)).Tab!;
        await PreviewAsync(vm, "cat");

        tab.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "my ")]);
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);

        Assert.Equal("my fox\n", tab.Document.Text);
        ReplaceSummaryItem item = Assert.Single(vm.Replace.Summary);
        Assert.Equal(FileReplaceResult.Skipped, item.Result);
        Assert.Equal("The tab changed after the preview: search again.", item.Reason);
    }

    [Fact]
    public async Task A_file_an_agent_rewrites_after_the_preview_is_refused_and_the_others_are_written()
    {
        string a = Write("a.md", "fox\n");
        string b = Write("b.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        File.WriteAllText(a, "fox, said the agent\n");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);

        Assert.Equal("fox, said the agent\n", Read(a));
        Assert.Equal("cat\n", Read(b));
        ReplaceSummaryItem stale = vm.Replace.Summary.Single(s => s.RelativePath == "a.md");
        Assert.Equal(FileReplaceResult.Skipped, stale.Result);
        Assert.Equal("Skipped: Changed since the search: search again.", stale.Detail);
        Assert.Equal("Replaced 1 match in 1 file. 1 file skipped.", vm.Replace.SummaryText);
    }

    [Fact]
    public async Task Files_changed_since_the_search_or_read_only_are_shown_unticked_with_the_reason()
    {
        string changed = Write("a.md", "fox\n");
        string readOnly = Write("b.md", "fox\n");
        Write("c.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        File.WriteAllText(changed, "fox fox\n");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);

        await PreviewAsync(vm, "cat");

        ReplaceInFilesViewModel r = vm.Replace;
        Assert.Equal(["c.md", "a.md", "b.md"], r.PreviewFiles.Select(f => f.RelativePath)); // the ones left alone come last
        ReplacePreviewFileViewModel a = r.PreviewFiles[1];
        Assert.False(a.CanReplace);
        Assert.Equal(false, a.IsChecked);
        Assert.Equal(ReplacePlanner.ChangedSinceSearchReason, a.Reason);
        a.IsChecked = true; // cannot be ticked
        Assert.Equal(false, a.IsChecked);
        Assert.Equal(ReplacePlanner.ReadOnlyReasonText, r.PreviewFiles[2].Reason);
        Assert.Equal("1 replacement in 1 file", r.TotalsText);

        await r.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal(3, r.Summary.Count);
        Assert.Equal("Replaced 1 match in 1 file. 2 files skipped.", r.SummaryText);
        Assert.Equal("fox\n", Read(readOnly));
        File.SetAttributes(readOnly, FileAttributes.Normal);
    }

    [Fact]
    public async Task Undo_restores_the_files_and_names_the_ones_changed_since()
    {
        string a = Write("a.md", "fox\r\nfox\n");
        string b = Write("b.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.True(vm.Replace.CanUndo);
        File.WriteAllText(b, "cat, then the agent\n");

        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);

        Assert.Equal("fox\r\nfox\n", Read(a));
        Assert.Equal("cat, then the agent\n", Read(b));
        Assert.False(vm.Replace.CanUndo);
        Assert.Equal("Undo Replace in Files restored 1 file. 1 file changed after the replace and was left as it is.", vm.Replace.SummaryText);
        Assert.Equal("Restored", vm.Replace.Summary.Single(s => s.RelativePath == "a.md").ResultText);
    }

    /// <summary>A first replace that wrote b.md on disk ("fox" to "cat"), with its summary dismissed.</summary>
    private async Task<(WindowViewModel Window, FindInFilesViewModel Panel, string OnDisk)> ReplacedOnDiskAsync()
    {
        string b = Write("b.md", "fox on disk\n");
        (WindowViewModel window, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.True(vm.Replace.CanUndo);
        vm.Replace.Close();
        return (window, vm, b);
    }

    [Fact]
    public async Task A_replace_that_changed_only_open_tabs_does_not_offer_the_undo_of_an_older_one()
    {
        string a = Write("a.md", "wolf in a tab\n");
        (WindowViewModel window, FindInFilesViewModel vm, string b) = await ReplacedOnDiskAsync();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(a, Ct)).Tab!;
        await SearchAsync("wolf");
        await PreviewAsync(vm, "lynx");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal("lynx in a tab\n", tab.Document.Text);

        Assert.False(vm.Replace.CanUndo); // the tab's change is undone with Ctrl+Z in the tab
        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);

        Assert.Equal("cat on disk\n", Read(b)); // the older replace was not undone in the latest one's name
        Assert.Equal(ReplaceStage.Summary, vm.Replace.Stage);
        Assert.StartsWith("Replaced 1 match in 1 file", vm.Replace.SummaryText, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_undo.Directory) && Directory.EnumerateDirectories(_undo.Directory).Any()); // its copies are gone
    }

    [Fact]
    public async Task A_replace_on_disk_and_in_a_tab_undoes_only_its_own_files()
    {
        string a = Write("a.md", "wolf in a tab\n");
        string c = Write("c.md", "wolf on disk\n");
        (WindowViewModel window, FindInFilesViewModel vm, string b) = await ReplacedOnDiskAsync();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(a, Ct)).Tab!;
        await SearchAsync("wolf");
        await PreviewAsync(vm, "lynx");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal("lynx on disk\n", Read(c));
        Assert.Equal("Undo Replace in Files", vm.Replace.UndoText);

        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);

        Assert.Equal("wolf on disk\n", Read(c));
        Assert.Equal("cat on disk\n", Read(b));
        Assert.Equal("lynx in a tab\n", tab.Document.Text);
        Assert.False(vm.Replace.CanUndo);
    }

    [Fact]
    public async Task A_replace_that_changed_nothing_keeps_the_undo_of_the_one_before_it_and_names_it()
    {
        string stale = Write("a.md", "wolf\n");
        string open = Write("c.md", "wolf\n");
        (WindowViewModel window, FindInFilesViewModel vm, string b) = await ReplacedOnDiskAsync();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(open, Ct)).Tab!;
        await SearchAsync("wolf");
        await PreviewAsync(vm, "lynx");
        File.WriteAllText(stale, "wolf, said the agent\n"); // refused on disk
        tab.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "my ")]); // refused in the tab
        var raised = new List<string?>();
        vm.Replace.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);
        Assert.Equal("Replaced 0 matches in 0 files. 2 files skipped.", vm.Replace.SummaryText);

        Assert.True(vm.Replace.CanUndo);
        Assert.Equal("Undo previous Replace in Files", vm.Replace.UndoText);
        Assert.StartsWith("This replace changed nothing.", vm.Replace.UndoToolTip, StringComparison.Ordinal);
        Assert.Contains(nameof(ReplaceInFilesViewModel.UndoText), raised);
        Assert.Contains(nameof(ReplaceInFilesViewModel.UndoToolTip), raised);

        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);
        Assert.Equal("fox on disk\n", Read(b));
        Assert.Equal("wolf, said the agent\n", Read(stale));
        Assert.Equal("my wolf\n", tab.Document.Text);
        Assert.Equal("Undo Replace in Files", vm.Replace.UndoText);
        Assert.False(vm.Replace.CanUndo);
    }

    [Fact]
    public async Task A_cancelled_preview_keeps_the_undo_of_the_last_replace()
    {
        string a = Write("a.md", "wolf\n");
        (_, FindInFilesViewModel vm, string b) = await ReplacedOnDiskAsync();
        await SearchAsync("wolf");
        await PreviewAsync(vm, "lynx");
        vm.Replace.Cancel();

        Assert.True(vm.Replace.CanUndo);
        Assert.Equal("Undo Replace in Files", vm.Replace.UndoText);
        await vm.Replace.UndoAsync().WaitAsync(Bound, Ct);
        Assert.Equal("fox on disk\n", Read(b));
        Assert.Equal("wolf\n", Read(a));
    }

    [Fact]
    public async Task After_Folio_closes_no_undo_and_no_copies_are_left()
    {
        (_, FindInFilesViewModel vm, string b) = await ReplacedOnDiskAsync();

        _undo.Dispose(); // Folio closes
        using var next = new ReplaceUndoStore(_undo.Directory); // and starts again

        Assert.False(vm.Replace.CanUndo);
        Assert.False(Directory.Exists(next.Directory) && Directory.EnumerateDirectories(next.Directory).Any());
        Assert.Equal("cat on disk\n", Read(b));
    }

    [Fact]
    public async Task A_panel_closed_during_the_write_keeps_no_undo_copies()
    {
        string a = Write("a.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        Task applying = vm.Replace.ApplyAsync();
        vm.Replace.Dispose(); // the window closes; the file being written is still finished
        await applying.WaitAsync(Bound, Ct);

        Assert.Equal("cat\n", Read(a));
        Assert.False(vm.Replace.CanUndo);
        Assert.False(Directory.Exists(_undo.Directory) && Directory.EnumerateDirectories(_undo.Directory).Any());
    }

    [Fact]
    public async Task Escape_and_Cancel_go_back_to_the_results_and_a_new_search_ends_the_preview()
    {
        string a = Write("a.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");

        Assert.True(vm.Escape());
        Assert.Equal(ReplaceStage.Idle, vm.Replace.Stage);
        Assert.Empty(vm.Replace.PreviewFiles);
        Assert.True(vm.CanPreviewReplace);

        await PreviewAsync(vm, "cat");
        _t.Dispatcher.Deferred = true;
        vm.SearchNow();
        Assert.Equal(ReplaceStage.Idle, vm.Replace.Stage);
        await PumpUntilAsync(() => vm.WhenIdle.IsCompleted && !vm.IsSearching, "the search");
        _t.Dispatcher.Deferred = false;
        Assert.Equal("fox\n", Read(a));
    }

    [Fact]
    public async Task The_summary_opens_a_file_and_Done_returns_to_the_results()
    {
        string a = Write("a.md", "fox\n");
        (WindowViewModel window, FindInFilesViewModel vm) = await SearchAsync("fox");
        await PreviewAsync(vm, "cat");
        await vm.Replace.ApplyAsync().WaitAsync(Bound, Ct);

        DocumentTabViewModel? tab = await vm.Replace.OpenAsync(vm.Replace.Summary[0]);

        Assert.Equal(a, tab!.FilePath);
        Assert.Equal("cat\n", tab.Document.Text);
        Assert.True(vm.Escape()); // Escape in the summary is Done
        Assert.Equal(ReplaceStage.Idle, vm.Replace.Stage);
        Assert.True(vm.Replace.CanUndo); // Undo stays until Folio closes or the next replace
        Assert.Single(window.Tabs);
    }

    [Fact]
    public async Task No_preview_while_a_newer_search_is_pending_or_without_results()
    {
        Write("a.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("wolf");
        Assert.Empty(vm.Files);
        Assert.False(vm.CanPreviewReplace);

        (_, vm) = await SearchAsync("fox");
        Assert.True(vm.CanPreviewReplace);
        _t.Dispatcher.Deferred = true; // the scheduled search never runs here
        vm.Query = "fo"; // a search is scheduled: the results no longer match the query
        Assert.False(vm.CanPreviewReplace);
        vm.Close();
    }

    [Fact]
    public async Task An_invalid_regex_is_reported_and_nothing_is_planned()
    {
        Write("a.md", "fox\n");
        (_, FindInFilesViewModel vm) = await SearchAsync("fox");
        var query = new FindInFilesQuery { Root = _root, Pattern = "(", IsRegex = true };

        await vm.Replace.PreviewAsync(query, "x", [.. vm.Files]).WaitAsync(Bound, Ct);

        Assert.StartsWith("The regular expression is not valid", vm.Replace.ErrorText, StringComparison.Ordinal);
        Assert.Equal(ReplaceStage.Idle, vm.Replace.Stage);
    }

    [Fact]
    public async Task The_command_has_its_key_and_opens_the_panel_with_the_Replace_box()
    {
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        Assert.True(_t.App.Commands.TryGet(CommandIds.SearchReplaceInFiles, out FolioCommand? command));
        Assert.Equal("Ctrl+Shift+H", command!.DefaultGesture);
        Assert.Equal("Replace in Files", command.DisplayName);
        int focus = 0;
        window.FindInFiles.ReplaceFocusRequested += (_, _) => focus++;

        await command.ExecuteAsync(null, Ct);

        Assert.True(window.FindInFiles.IsOpen);
        Assert.True(window.FindInFiles.IsReplaceVisible);
        Assert.Equal(1, focus);
        window.FindInFiles.Close();
    }
}
