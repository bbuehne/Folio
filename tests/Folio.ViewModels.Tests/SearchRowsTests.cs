using Folio.ViewModels.Search;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The results and the preview of Find in Files as a list of visible rows, and the keys in it (ADR 0896).</summary>
public sealed class SearchRowsTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeDispatcher _ui = new() { Deferred = true };
    private readonly FindInFilesViewModel _search;

    public SearchRowsTests()
    {
        File.WriteAllText(_temp.File("a.md"), "needle one\ntwo needle\n");
        File.WriteAllText(_temp.File("b.md"), "needle three\n");
        _search = new FindInFilesViewModel(new Host(_temp.Path), _ui);
    }

    public void Dispose()
    {
        _search.Dispose();
        _temp.Dispose();
    }

    private static string[] Lines(SearchRows rows) => [.. rows.Rows.Select(Line)];

    private static string Line(object row) => row switch
    {
        FindInFilesFileViewModel file => file.FileName,
        FindInFilesMatchViewModel match => $" {match.Line}",
        ReplacePreviewFileViewModel file => $"{file.FileName} {file.CheckedCount}",
        ReplacePreviewMatchViewModel match => $" {match.Line} {match.IsChecked}",
        ReplaceSummaryItem item => $"{item.RelativePath} {item.ResultText}",
        _ => "?",
    };

    private async Task PumpAsync(Task work)
    {
        while (!work.IsCompleted || _ui.Pending > 0)
        {
            _ui.Pump();
            await Task.Delay(1, TestToken.Ct);
        }

        await work;
    }

    private async Task SearchAsync(string text)
    {
        _search.Open(text);
        await PumpAsync(_search.WhenIdle).WaitAsync(TimeSpan.FromSeconds(30), TestToken.Ct);
    }

    [Fact]
    public async Task Rows_are_the_files_with_the_matches_of_open_ones_below()
    {
        using var rows = new SearchRows(_search.Files, _ui);
        Assert.Empty(rows.Rows);
        await SearchAsync("needle");
        Assert.Equal(["a.md", " 1", " 2", "b.md", " 1"], Lines(rows));

        rows.Fold(rows.Rows[0]);
        Assert.Equal(["a.md", "b.md", " 1"], Lines(rows));
        rows.Fold(rows.Rows[0]);
        Assert.Equal(["a.md", " 1", " 2", "b.md", " 1"], Lines(rows));
    }

    [Fact]
    public async Task The_arrow_keys_go_through_the_rows_and_open_and_close_files()
    {
        await SearchAsync("needle");
        using var rows = new SearchRows(_search.Files, _ui);
        Assert.Equal(-1, rows.SelectedIndex);

        rows.Move(1);
        Assert.Equal(0, rows.SelectedIndex);
        rows.StepIn();
        Assert.Equal(1, rows.SelectedIndex);
        rows.Move(100);
        Assert.Equal(4, rows.SelectedIndex);
        rows.StepOut();
        Assert.Equal(3, rows.SelectedIndex);
        rows.StepOut();
        Assert.Equal(["a.md", " 1", " 2", "b.md"], Lines(rows));
        rows.StepOut(); // closed already
        Assert.Equal(3, rows.SelectedIndex);
        rows.StepIn();
        Assert.Equal(5, rows.Rows.Count);
        rows.MoveToEdge(last: false);
        Assert.Equal(0, rows.SelectedIndex);
        rows.Move(-1);
        Assert.Equal(0, rows.SelectedIndex);
        rows.MoveToEdge(last: true);
        Assert.Equal(4, rows.SelectedIndex);
    }

    [Fact]
    public async Task Closing_a_file_selects_it_when_one_of_its_matches_was_selected()
    {
        await SearchAsync("needle");
        using var rows = new SearchRows(_search.Files, _ui);
        rows.Select(rows.Rows[2]);
        rows.Fold(rows.Rows[3]);
        Assert.Equal(2, rows.SelectedIndex); // of the other file
        rows.Fold(rows.Rows[0]);
        Assert.Same(_search.Files[0], rows.Selected);
    }

    [Fact]
    public async Task A_new_search_drops_the_selection_and_many_changes_give_one_event()
    {
        await SearchAsync("needle");
        using var rows = new SearchRows(_search.Files, _ui);
        rows.Move(1);
        int changed = 0, selected = 0;
        rows.Changed += (_, _) => changed++;
        rows.SelectionChanged += (_, _) => selected++;

        rows.Fold(rows.Rows[0]);
        rows.Fold(rows.Rows[0]);
        rows.Fold(rows.Rows[0]);
        Assert.Equal(0, changed);
        _ui.Pump();
        Assert.Equal(1, changed);

        await SearchAsync("three");
        Assert.Null(rows.Selected);
        Assert.Equal(1, selected);
        Assert.Equal(["b.md", " 1"], Lines(rows));
    }

    [Fact]
    public async Task The_preview_is_ticked_by_file_and_by_match_and_the_summary_has_plain_rows()
    {
        await SearchAsync("needle");
        _search.ReplaceText = "pin";
        using var preview = new SearchRows(_search.Replace.PreviewFiles, _ui);
        using var summary = new SearchRows(_search.Replace.Summary, _ui);
        await PumpAsync(_search.PreviewReplaceAsync());
        Assert.Equal(["a.md 2", " 1 True", " 2 True", "b.md 1", " 1 True"], Lines(preview));

        int changed = 0;
        preview.Changed += (_, _) => changed++;
        preview.Tick(preview.Rows[1]);
        preview.Tick(preview.Rows[3]);
        _ui.Pump();
        Assert.Equal(1, changed);
        Assert.Equal(["a.md 1", " 1 False", " 2 True", "b.md 0", " 1 False"], Lines(preview));

        await PumpAsync(_search.Replace.ApplyAsync());
        Assert.Equal(["a.md Changed"], Lines(summary));
        summary.Move(1);
        summary.StepIn();
        summary.StepOut();
        summary.Tick(summary.Rows[0]);
        Assert.Equal(0, summary.SelectedIndex);
        Assert.Equal("needle one\ntwo pin\n", await File.ReadAllTextAsync(_temp.File("a.md"), TestToken.Ct));
        Assert.Equal("needle three\n", await File.ReadAllTextAsync(_temp.File("b.md"), TestToken.Ct));
    }

    private sealed class Host(string root) : IFindInFilesHost
    {
        public string? Root => root;

        public Task<DocumentTabViewModel?> OpenFileAsync(string path) => Task.FromResult<DocumentTabViewModel?>(null);
    }
}
