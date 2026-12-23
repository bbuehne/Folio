using System.Text;
using Folio.Core.Git;
using Folio.Core.Tests.Git;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Git;
using Folio.ViewModels.Workspace;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Changes, Show Changes Since Last Commit, and the marks in the tree, with repositories of the real git (folio-d64.7, ADR 0873).</summary>
public sealed class ChangesSinceCommitTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly TempGit _git = new();

    // Git answers are applied by the test, on its own thread, as the app does on the UI thread.
    private readonly FakeDispatcher _ui = new() { Deferred = true };

    public ChangesSinceCommitTests() => _t.App.AttachGit(new GitSource(_git.Options), dispatcher: _ui);

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _git.Dispose();
    }

    private async Task<(DocumentTabViewModel Tab, ComparisonPage Page)> OpenAsync(string name)
    {
        DocumentTabViewModel tab = (await (_t.App.MostRecentWindow ?? _t.App.NewWindow()).OpenDocumentAsync(_git.P(name), Ct)).Tab!;
        var page = new ComparisonPage(tab);
        tab.PageLink = page;
        return (tab, page);
    }

    private async Task RunAsync() =>
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.ViewShowChangesSinceCommit, null, Ct));

    [Fact]
    public void It_is_in_the_palette_without_a_default_shortcut_and_needs_a_tab()
    {
        FolioCommand command = _t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewShowChangesSinceCommit);
        Assert.Equal("Show Changes Since Last Commit", command.DisplayName);
        Assert.Null(command.DefaultGesture);
        Assert.Null(command.ScopedGesture);
        Assert.False(command.IsEnabled);
    }

    [Fact]
    public async Task It_compares_the_last_commit_with_the_buffer()
    {
        _git.Init();
        _git.Write("a.md", "one\n");
        _git.Commit();
        _git.Write("a.md", "two\n");
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md");
        await RunAsync();
        (string text, string label) = Assert.Single(page.Comparisons);
        Assert.Equal("one\n", text);
        Assert.Equal($"Last commit ({_git.Git("rev-parse", "HEAD")[..7]})", label);
        Assert.Empty(tab.WhatChangedText);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task Line_endings_alone_are_no_changes_and_do_not_mark_every_line()
    {
        _git.Init();
        _git.Write("a.md", "one\ntwo\n");
        _git.Commit();
        _git.Write("a.md", "one\r\ntwo\r\n");
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md");
        await RunAsync();
        Assert.Empty(page.Comparisons);
        Assert.Empty(page.ReadOnlyDiffs);
        Assert.StartsWith("No changes since the last commit (", tab.WhatChangedText, StringComparison.Ordinal);
        Assert.EndsWith("). Only line endings differ.", tab.WhatChangedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_windows_1252_version_is_read_as_the_file_is()
    {
        _git.Init();
        _git.Write("a.md", [.. "caf"u8, 0xE9, (byte)'\n']);
        _git.Commit();
        _git.Write("a.md", [.. "caf"u8, 0xE9, .. " two\n"u8]);
        (_, ComparisonPage page) = await OpenAsync("a.md");
        await RunAsync();
        Assert.Equal("caf\u00E9\n", page.Comparisons.Select(c => c.Text).Concat(page.ReadOnlyDiffs.Select(d => d.Text)).Single());
    }

    [Fact]
    public async Task A_renamed_file_names_where_it_was()
    {
        _git.Init();
        _git.Write("old.md", "one\n");
        _git.Commit();
        _git.Git("mv", "old.md", "new.md");
        _git.Write("new.md", "two\n");
        (_, ComparisonPage page) = await OpenAsync("new.md");
        await RunAsync();
        Assert.EndsWith(", as old.md", Assert.Single(page.Comparisons).Label, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_says_why_there_is_nothing_to_show()
    {
        DocumentTabViewModel untitled = _t.App.NewWindow().NewDocument();
        await RunAsync();
        Assert.StartsWith("Save this document first", untitled.WhatChangedText, StringComparison.Ordinal);

        _git.Write("a.md", "one\n");
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md");
        await RunAsync();
        Assert.Equal("This file is not in a Git repository Folio can read.", tab.WhatChangedText);

        _git.Init();
        await RunAsync();
        Assert.Equal("This Git repository has no commit yet.", tab.WhatChangedText);

        _git.Git("commit", "-q", "--allow-empty", "-m", "empty");
        await RunAsync();
        Assert.Equal("The last commit does not have this file.", tab.WhatChangedText);

        _git.Commit();
        await RunAsync();
        Assert.StartsWith("No changes since the last commit (", tab.WhatChangedText, StringComparison.Ordinal);
        Assert.EndsWith(").", tab.WhatChangedText, StringComparison.Ordinal);

        _git.Write(".git/HEAD", "nonsense\n");
        await RunAsync();
        Assert.Equal("Folio could not read this file's Git repository.", tab.WhatChangedText);
        Assert.Empty(page.Comparisons);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task The_tree_marks_files_and_the_folders_above_them_in_words_too()
    {
        _git.Init();
        _git.Write("clean.md", "x\n");
        _git.Write("sub/changed.md", "x\n");
        _git.Write("quiet/clean.md", "x\n");
        _git.Write(".gitignore", "*.log\n");
        _git.Commit();
        _git.Write("sub/changed.md", "y\n");
        _git.Write("new.md", "x\n");
        _git.Write("a.log", "x\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_git.Repo);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);
        Task idle = _t.App.WhenGitStatusIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);
        while (!idle.IsCompleted)
        {
            _ui.Pump();
            await Task.Delay(5, Ct);
        }

        await idle;

        WorkspaceItemViewModel Row(string name) => workspace.Items.Single(i => i.Name == name);
        Assert.Equal(("U", "new.md, Git: untracked"), (Row("new.md").GitMark, Row("new.md").AccessibleName));
        Assert.EndsWith("Git: untracked", Row("new.md").ToolTipText, StringComparison.Ordinal);
        Assert.Equal(("", "clean.md"), (Row("clean.md").GitMark, Row("clean.md").AccessibleName));
        Assert.Equal(("", "a.log, Git: ignored"), (Row("a.log").GitMark, Row("a.log").AccessibleName));
        Assert.Equal(("\u2022", "sub, Git: contains changes"), (Row("sub").GitMark, Row("sub").AccessibleName));
        Assert.Equal(("", "quiet"), (Row("quiet").GitMark, Row("quiet").AccessibleName));

        // A folder listed after the read has its marks at once.
        WorkspaceItemViewModel? changed = await workspace.RevealAsync(_git.P("sub/changed.md"));
        Assert.Equal("M", changed!.GitMark);

        // Closing the folder ends it.
        window.CloseFolder();
        Assert.Empty(_t.App.Git!.WatchedFolders);
    }
}
