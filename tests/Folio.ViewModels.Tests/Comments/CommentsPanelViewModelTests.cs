using Folio.Core.Bridge.Protocol;
using Folio.Core.Comments;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Comments;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Folio.ViewModels.History;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Tests.Editor;
using Xunit;
using DocTextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests.Comments;

/// <summary>The Comments panel's model over a real store in a temp folder (ADR 0869, third addendum; folio-d64.6.3).</summary>
public sealed class CommentsPanelViewModelTests : IDisposable
{
    private const string Text = "# Title\n\nThe quick brown fox jumps over the lazy dog.\n\nA second paragraph is here.\n\nA third one closes the document.\n";
    private static readonly CommentAuthor Agent = new(CommentAuthorKind.Agent, "Claude");

    /// <summary>The panel's model belongs to one thread, as in the app. Without this, a pass could end on a pool thread in the middle of a call.</summary>
    private readonly TestUiThread _ui = new();
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly CommentStore _store;

    public CommentsPanelViewModelTests()
    {
        _store = new CommentStore(_t.Temp.File("comments"), _time) { LockTimeout = TimeSpan.FromMilliseconds(200) };
        _t.App.AttachComments(_store, time: _time);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _ui.Dispose();
    }

    private async Task<(DocumentTabViewModel Tab, FakePage Page)> OpenAsync(string name = "a.md", string text = Text)
    {
        string path = File.Exists(_t.Temp.File(name)) ? _t.Temp.File(name) : _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        var page = new FakePage(tab);
        tab.PageLink = page;
        await tab.Comments.WhenIdleAsync();
        return (tab, page);
    }

    /// <summary>Stores a comment as another Folio or an earlier session would.</summary>
    private async Task<ReviewComment> SeedAsync(string path, string passage, string text, string? source = null)
    {
        CommentChangeResult added = await _store.AddAsync(path, Anchor(source ?? Text, passage), text, [], Ct);
        Assert.True(added.Succeeded, added.Reason);
        _time.Advance(TimeSpan.FromMinutes(1));
        return added.Comment!;
    }

    private static CommentAnchor Anchor(string source, string passage) => CommentAnchors.Create(source, RangeOf(source, passage))!;

    private static CommentRange RangeOf(string source, string passage)
    {
        int at = source.IndexOf(passage, StringComparison.Ordinal);
        Assert.True(at >= 0);
        int line = source[..at].Count(c => c == '\n') + 1;
        int column = at - (source.LastIndexOf('\n', Math.Max(0, at - 1)) + 1) + 1;
        return new CommentRange(line, column, line, column + passage.Length);
    }

    /// <summary>What the change monitor reports when another process wrote the comments of <paramref name="tab"/>'s file.</summary>
    private async Task ReportStoreChangeAsync(DocumentTabViewModel tab)
    {
        string file = Path.Combine(_store.RootDirectory, CommentStore.FileNameFor(tab.FilePath)!);
        Assert.True(_t.App.Comments!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), _store.RootDirectory, file, FolderEntryChangeKind.Changed, false, ChildrenOnly: true)));
        _time.Advance(CommentsPanelViewModel.StoreDelay);
        await tab.Comments.WhenIdleAsync();
    }

    /// <summary>One edit that leaves the tab with <paramref name="text"/>.</summary>
    private static void SetText(DocumentTabViewModel tab, string text)
    {
        string[] lines = tab.Document.Text.Split('\n');
        tab.ApplyEdits([new DocTextEdit(1, 1, lines.Length, lines[^1].Length + 1, text)]);
    }

    private async Task EditAsync(DocumentTabViewModel tab, string text)
    {
        SetText(tab, text);
        _time.Advance(CommentsPanelViewModel.EditDelay);
        await tab.Comments.WhenIdleAsync();
    }

    // ---- the list ----------------------------------------------------------------------------------------------------

    [Fact]
    public Task Open_comments_come_in_document_order_and_resolved_ones_in_their_own_part() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment third = await SeedAsync(path, "third one", "On the third");
        ReviewComment first = await SeedAsync(path, "brown fox", "On the first");
        ReviewComment done = await SeedAsync(path, "second paragraph", "Done already");
        await _store.ResolveAsync(path, done.Id, Agent, Ct);

        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        CommentsPanelViewModel panel = tab.Comments;

        Assert.Equal([first.Id, third.Id], panel.Open.Select(r => r.Id));
        Assert.Equal([done.Id], panel.Resolved.Select(r => r.Id));
        Assert.False(panel.IsResolvedExpanded);
        Assert.Equal("Resolved (1)", panel.ResolvedHeading);
        Assert.Equal("brown fox", panel.Open[0].Quote);
        Assert.Equal("Line 3", panel.Open[0].StateText);
        Assert.False(panel.Open[0].NeedsAttention);
        Assert.StartsWith("Resolved by Agent (Claude), ", panel.Resolved[0].ResolutionText, StringComparison.Ordinal);
        Assert.True(panel.Resolved[0].CanReopen);
        Assert.False(panel.Resolved[0].CanResolve);
        Assert.Equal(new HashSet<string> { first.Id, third.Id }, page.Marks.Select(m => m.Id).ToHashSet()); // resolved comments have no marks
        Assert.Empty(tab.CommentNoticeText); // what was there at open is no news
    });

    [Fact]
    public Task The_state_is_in_words_and_a_lost_comment_keeps_its_quote_but_has_no_go_to() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "The quick brown fox jumps over the lazy dog.", "Too well known");
        await SeedAsync(path, "A second paragraph is here.", "Remove?");
        (DocumentTabViewModel tab, _) = await OpenAsync();

        await EditAsync(tab, Text.Replace("lazy dog", "sleeping dog", StringComparison.Ordinal));
        CommentItemViewModel changed = tab.Comments.Open[0];
        Assert.Equal("Line 3, text changed", changed.StateText);
        Assert.True(changed.NeedsAttention);
        Assert.True(changed.CanGoTo);
        Assert.Contains("text changed", changed.AccessibleName, StringComparison.Ordinal);

        await EditAsync(tab, "Nothing of it is left.\n");
        CommentItemViewModel lost = tab.Comments.Open[^1];
        Assert.Equal("Passage not found", lost.StateText);
        Assert.False(lost.GoToCommand.CanExecute(null));
        Assert.Equal("A second paragraph is here.", lost.Quote);
    });

    [Fact]
    public Task Go_to_reveals_the_passage_where_it_is_now() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "x");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        SetText(tab, "New first line\n" + Text); // the passages were not looked for again yet

        await tab.Comments.Open[0].GoToCommand.ExecuteAsync(null);

        Assert.Equal(4, tab.PendingRevealLine);
        Assert.Equal(11, tab.PendingRevealColumn);
    });

    [Fact]
    public Task Agent_text_and_names_are_shown_as_they_are_and_as_a_claim() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment comment = await SeedAsync(path, "brown fox", "x");
        await _store.ReplyAsync(path, comment.Id, "See [this](https://example.com) **now**", Agent, cancellationToken: Ct);
        (DocumentTabViewModel tab, _) = await OpenAsync();

        CommentReplyViewModel reply = Assert.Single(tab.Comments.Open[0].Replies);
        Assert.Equal("Agent (Claude)", reply.AuthorText);
        Assert.Equal("See [this](https://example.com) **now**", reply.Text);
        Assert.Contains(", 1 reply", tab.Comments.Open[0].AccessibleName, StringComparison.Ordinal);
    });

    // ---- a new comment -----------------------------------------------------------------------------------------------

    [Fact]
    public Task Add_comment_opens_the_panel_with_the_passage_and_saving_shows_the_comment() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        WindowViewModel window = _t.App.MostRecentWindow!;
        page.Select(RangeOf(Text, "brown fox"));
        var focus = new List<CommentFocusEventArgs>();
        tab.Comments.FocusRequested += (_, e) => focus.Add(e);

        await _t.App.Commands.ExecuteAsync(CommandIds.EditAddComment, cancellationToken: Ct);

        Assert.True(window.IsCommentsPanelOpen);
        Assert.True(tab.Comments.IsComposing);
        Assert.Equal("brown fox", tab.Comments.DraftQuote);
        Assert.Equal("Line 3", tab.Comments.DraftPlace);
        Assert.True(focus is [{ Target: CommentFocusTarget.Draft, Enters: true }]);
        Assert.False(tab.Comments.SaveDraftCommand.CanExecute(null));

        tab.Comments.DraftText = "Which fox?";
        await tab.Comments.SaveDraftCommand.ExecuteAsync(null);
        await tab.Comments.WhenIdleAsync();

        CommentItemViewModel row = Assert.Single(tab.Comments.Open);
        Assert.Equal("Which fox?", row.Text);
        Assert.False(tab.Comments.IsComposing);
        Assert.Equal("Comment added.", tab.Comments.StatusText);
        Assert.Same(row, focus[^1].Item);
        Assert.False(focus[^1].Enters);
        Assert.Equal([row.Id], page.Marks.Select(m => m.Id));
        Assert.False(tab.IsDirty);
        Assert.Equal(Text, File.ReadAllText(tab.FilePath!));
    });

    [Fact]
    public Task The_anchor_is_made_from_the_text_the_page_answered_for() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        TextDocument asked = tab.Document;
        page.Answer = () => new CommentPassage(CommentPassageStatus.Found, EditPane.Editor, asked, RangeOf(Text, "brown fox"));
        SetText(tab, "X\nX\nX\n" + Text);

        await tab.Comments.StartDraftAsync();

        Assert.Equal("brown fox", tab.Comments.DraftQuote);
    });

    [Fact]
    public Task What_is_being_written_survives_a_tab_switch_a_store_change_and_a_second_add_comment() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment comment = await SeedAsync(path, "third one", "x");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        page.Select(RangeOf(Text, "brown fox"));
        await tab.Comments.StartDraftAsync();
        tab.Comments.DraftText = "half a thou";
        CommentItemViewModel row = tab.Comments.Open[0];
        row.ReplyCommand.Execute(null);
        row.ReplyText = "half a reply";

        await OpenAsync("b.md");
        await _store.ReplyAsync(path, comment.Id, "Done", Agent, cancellationToken: Ct);
        await ReportStoreChangeAsync(tab);
        _t.App.MostRecentWindow!.ActiveTab = tab;
        await tab.Comments.WhenIdleAsync();
        page.Select(RangeOf(Text, "second paragraph"));
        Assert.Null(await tab.Comments.StartDraftAsync());

        Assert.Equal("half a thou", tab.Comments.DraftText);
        Assert.Equal("brown fox", tab.Comments.DraftQuote);
        Assert.Contains("Save or cancel", tab.Comments.StatusText, StringComparison.Ordinal);
        Assert.Same(row, tab.Comments.Open[0]);
        Assert.Equal("half a reply", row.ReplyText);
        Assert.True(row.IsReplying);
        Assert.Single(row.Replies);
    });

    [Fact]
    public Task A_write_that_fails_says_why_and_keeps_the_text() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "third one", "x");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        page.Select(RangeOf(Text, "brown fox"));
        await tab.Comments.StartDraftAsync();
        tab.Comments.DraftText = "keep me";
        CommentItemViewModel row = tab.Comments.Open[0];
        row.ReplyCommand.Execute(null);
        row.ReplyText = "keep me too";

        string lockFile = Path.Combine(_store.RootDirectory, Path.ChangeExtension(CommentStore.FileNameFor(path)!, ".lock"));
        using (new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await tab.Comments.SaveDraftCommand.ExecuteAsync(null);
            await row.SendReplyCommand.ExecuteAsync(null);
        }

        Assert.NotEmpty(tab.Comments.DraftError);
        Assert.Equal("keep me", tab.Comments.DraftText);
        Assert.True(tab.Comments.IsComposing);
        Assert.False(tab.Comments.IsSavingDraft);
        Assert.NotEmpty(row.ReplyError);
        Assert.Equal("keep me too", row.ReplyText);

        await tab.Comments.SaveDraftCommand.ExecuteAsync(null);
        Assert.Empty(tab.Comments.DraftError);
        Assert.Equal(2, tab.Comments.Open.Count);
    });

    [Theory]
    [InlineData(CommentStatus.NotFound)]
    [InlineData(CommentStatus.Invalid)]
    [InlineData(CommentStatus.Excluded)]
    [InlineData(CommentStatus.LimitReached)]
    [InlineData(CommentStatus.Unreadable)]
    [InlineData(CommentStatus.NewerVersion)]
    [InlineData(CommentStatus.Busy)]
    [InlineData(CommentStatus.Failed)]
    public void Every_failure_has_its_words(CommentStatus status) => Assert.EndsWith(".", CommentsText.Explain(status, null), StringComparison.Ordinal);

    [Fact]
    public Task An_untitled_document_and_a_secret_file_take_no_comment_and_say_why() => _ui.RunAsync(async () =>
    {
        WindowViewModel window = _t.App.NewWindow();
        await _t.App.Commands.ExecuteAsync(CommandIds.FileNew, cancellationToken: Ct);
        DocumentTabViewModel untitled = window.ActiveTab!;
        await _t.App.Commands.ExecuteAsync(CommandIds.EditAddComment, cancellationToken: Ct);
        Assert.Contains("Save this document first", untitled.CommentNoticeText, StringComparison.Ordinal);
        Assert.False(window.IsCommentsPanelOpen);
        Assert.Equal(untitled.CommentNoticeText, untitled.Comments.EmptyText);

        (DocumentTabViewModel secret, _) = await OpenAsync(".env", "A=1\n");
        await _t.App.Commands.ExecuteAsync(CommandIds.EditAddComment, cancellationToken: Ct);
        Assert.Equal(CommentStore.WhyExcluded(secret.FilePath, []), secret.CommentNoticeText);
        Assert.NotEmpty(secret.CommentNoticeText);
        Assert.False(secret.Comments.IsComposing);
    });

    [Fact]
    public Task Without_a_passage_the_status_bar_says_why_and_the_next_edit_clears_it() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        page.Answer = () => new CommentPassage(CommentPassageStatus.NoSelection, EditPane.Preview);

        await _t.App.Commands.ExecuteAsync(CommandIds.EditAddComment, cancellationToken: Ct);

        Assert.Equal("Select some text first.", tab.CommentNoticeText);
        Assert.False(_t.App.MostRecentWindow!.IsCommentsPanelOpen);
        SetText(tab, Text + "x");
        Assert.Empty(tab.CommentNoticeText);
    });

    // ---- actions -----------------------------------------------------------------------------------------------------

    [Fact]
    public Task Resolve_and_reopen_move_the_same_row_and_the_keyboard_goes_to_the_next_comment() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        await SeedAsync(path, "second paragraph", "two");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        CommentsPanelViewModel panel = tab.Comments;
        (CommentItemViewModel one, CommentItemViewModel two) = (panel.Open[0], panel.Open[1]);
        CommentFocusEventArgs? focus = null;
        panel.FocusRequested += (_, e) => focus = e;

        await one.ResolveCommand.ExecuteAsync(null);
        Assert.Same(two, Assert.Single(panel.Open));
        Assert.Same(one, Assert.Single(panel.Resolved));
        Assert.Same(two, focus!.Item);
        Assert.Equal([two.Id], page.Marks.Select(m => m.Id));

        await two.ResolveCommand.ExecuteAsync(null);
        Assert.Equal(CommentFocusTarget.Panel, focus!.Target);
        Assert.Empty(page.Marks);

        await one.ReopenCommand.ExecuteAsync(null);
        Assert.Same(one, Assert.Single(panel.Open));
        Assert.Same(one, focus!.Item);
        Assert.True((await _store.ListAsync(path, Ct)).Comments.Single(c => c.Id == one.Id).IsOpen);
    });

    [Fact]
    public Task Delete_asks_first_and_then_goes_to_the_next_comment_else_the_one_before() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        await SeedAsync(path, "second paragraph", "two");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        CommentItemViewModel one = tab.Comments.Open[0];
        CommentItemViewModel two = tab.Comments.Open[1];
        CommentFocusEventArgs? focus = null;
        tab.Comments.FocusRequested += (_, e) => focus = e;

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await two.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(2, tab.Comments.Open.Count);
        Assert.Contains("two", _t.Dialogs.Confirms[^1].Message, StringComparison.Ordinal);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await two.DeleteCommand.ExecuteAsync(null);
        Assert.Same(one, Assert.Single(tab.Comments.Open));
        Assert.Same(one, focus!.Item);
        Assert.Single((await _store.ListAsync(path, Ct)).Comments);
    });

    [Fact]
    public Task A_reply_is_saved_as_yours_and_closes_its_box() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        CommentItemViewModel row = tab.Comments.Open[0];
        row.ReplyCommand.Execute(null);
        row.ReplyText = "More";

        await row.SendReplyCommand.ExecuteAsync(null);

        Assert.Equal("You", Assert.Single(row.Replies).AuthorText);
        Assert.False(row.IsReplying);
        Assert.Empty(row.ReplyText);
        Assert.Empty(tab.CommentNoticeText); // your own reply is no news
    });

    [Fact]
    public Task A_comment_deleted_elsewhere_stays_while_a_reply_to_it_is_being_written() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment comment = await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        CommentItemViewModel row = tab.Comments.Open[0];
        row.ReplyCommand.Execute(null);
        row.ReplyText = "a long answer";

        await _store.DeleteAsync(path, comment.Id, Ct);
        await ReportStoreChangeAsync(tab);

        Assert.Same(row, Assert.Single(tab.Comments.Open));
        Assert.True(row.IsGone);
        Assert.Equal("Deleted somewhere else", row.StateText);
        Assert.Equal("a long answer", row.ReplyText);
        Assert.NotEmpty(row.ReplyError);
        Assert.False(row.SendReplyCommand.CanExecute(null));
        Assert.Empty(page.Marks);

        row.CancelReplyCommand.Execute(null);
        Assert.Empty(tab.Comments.Open);
    });

    // ---- following the store -----------------------------------------------------------------------------------------

    [Fact]
    public Task An_agents_reply_is_announced_and_nothing_takes_the_keyboard() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment comment = await SeedAsync(path, "brown fox", "Which fox?");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        int focused = 0;
        tab.Comments.FocusRequested += (_, _) => focused++;

        await _store.ReplyAsync(path, comment.Id, "The red one.", Agent, resolve: true, Ct);
        await ReportStoreChangeAsync(tab);

        Assert.Equal("Agent (Claude) replied to your comment \"Which fox?\" and resolved it.", tab.CommentNoticeText);
        Assert.Equal(0, focused);
        Assert.False(_t.App.MostRecentWindow!.IsCommentsPanelOpen);
        Assert.Single(tab.Comments.Resolved);

        SetText(tab, Text + "typing goes on");
        Assert.NotEmpty(tab.CommentNoticeText); // it stays until the person looks at the comments
        _t.App.MostRecentWindow!.ToggleCommentsPanel();
        Assert.Empty(tab.CommentNoticeText);
    });

    [Fact]
    public Task Several_store_events_are_one_read_and_an_unchanged_revision_changes_nothing() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        int refreshed = 0;
        tab.Comments.Refreshed += (_, _) => refreshed++;
        int sent = page.Sends;

        string file = Path.Combine(_store.RootDirectory, CommentStore.FileNameFor(path)!);
        for (int i = 0; i < 5; i++)
        {
            _t.App.Comments!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), _store.RootDirectory, file, FolderEntryChangeKind.Changed, false, ChildrenOnly: true));
            Assert.Equal(1, _time.ActiveTimers);
        }

        _time.Advance(CommentsPanelViewModel.StoreDelay);
        await tab.Comments.WhenIdleAsync();
        Assert.Equal(0, refreshed);
        Assert.Equal(sent, page.Sends);
    });

    [Fact]
    public Task A_change_of_another_files_comments_or_of_another_folder_is_ignored() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, _) = await OpenAsync();
        string other = Path.Combine(_store.RootDirectory, "other.json");
        Assert.True(_t.App.Comments!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), _store.RootDirectory, other, FolderEntryChangeKind.Changed, false, ChildrenOnly: true)));
        Assert.False(_t.App.Comments!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), _t.Temp.Path, other, FolderEntryChangeKind.Changed, false, ChildrenOnly: true)));
        Assert.Equal(0, _time.ActiveTimers);
        Assert.Empty(tab.Comments.Open);
    });

    [Fact]
    public Task A_rename_onto_the_file_counts_as_a_change_of_it() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, _) = await OpenAsync();
        await SeedAsync(tab.FilePath!, "brown fox", "from elsewhere");
        string file = Path.Combine(_store.RootDirectory, CommentStore.FileNameFor(tab.FilePath)!);
        _t.App.Comments!.OnFolderChange(new FolderEntryChange(_time.GetUtcNow(), _store.RootDirectory, file + ".tmp", FolderEntryChangeKind.Renamed, false, OldPath: file, ChildrenOnly: true));
        _time.Advance(CommentsPanelViewModel.StoreDelay);
        await tab.Comments.WhenIdleAsync();
        Assert.Single(tab.Comments.Open);
    });

    [Fact]
    public Task Comments_that_cannot_be_read_leave_a_note_and_the_rows_stay() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        await File.WriteAllTextAsync(Path.Combine(_store.RootDirectory, CommentStore.FileNameFor(path)!), "{ not json", Ct);

        await ReportStoreChangeAsync(tab);

        Assert.NotEmpty(tab.Comments.NoteText);
        Assert.Single(tab.Comments.Open);
    });

    [Fact]
    public Task Deleting_all_comments_empties_open_tabs_and_their_marks() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        Assert.Single(page.Marks);

        await tab.Comments.ResolveAsync(tab.Comments.Open[0]);
        Assert.NotEmpty(tab.Comments.StatusText);

        CommentDeleteAllResult result = await _t.App.Comments!.DeleteAllAsync();
        await tab.Comments.WhenIdleAsync();

        Assert.Equal(1, result.FilesDeleted);
        Assert.Empty(tab.Comments.Open);
        Assert.Empty(tab.Comments.Resolved);
        Assert.Empty(page.Marks);
        Assert.Empty(tab.Comments.StatusText); // what was said about a comment that is gone
    });

    // ---- stored places -----------------------------------------------------------------------------------------------

    [Fact]
    public Task Stored_places_follow_saved_text_and_never_unsaved_edits() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, _) = await OpenAsync();

        await EditAsync(tab, "New\n" + Text);
        Assert.Equal("Line 4", tab.Comments.Open[0].StateText); // the panel follows the edit
        Assert.Equal(3, (await _store.ListAsync(path, Ct)).Comments[0].Anchor.StartLine); // the store does not
        await ReportStoreChangeAsync(tab);
        Assert.Equal(3, (await _store.ListAsync(path, Ct)).Comments[0].Anchor.StartLine);

        Assert.True(await tab.SaveAsync(Ct));
        _time.Advance(CommentsPanelViewModel.EditDelay);
        await tab.Comments.WhenIdleAsync();
        Assert.Equal(4, (await _store.ListAsync(path, Ct)).Comments[0].Anchor.StartLine);
    });

    [Fact]
    public Task A_tab_that_starts_with_unsaved_text_does_not_store_places_from_it() => _ui.RunAsync(async () =>
    {
        // A tab restored with unsaved changes (hot exit) has text that is not the file's when the comments are attached.
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        CommentHub hub = tab.CommentHub!;
        tab.CommentHub = null;
        SetText(tab, "New\n" + Text);

        tab.CommentHub = hub;
        await tab.Comments.WhenIdleAsync();

        Assert.Equal("Line 4", tab.Comments.Open[0].StateText);
        Assert.Equal(3, (await _store.ListAsync(path, Ct)).Comments[0].Anchor.StartLine);
    });

    [Fact]
    public Task Save_as_leaves_the_comments_with_the_old_file_and_keeps_what_is_being_written() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        page.Select(RangeOf(Text, "third one"));
        await tab.Comments.StartDraftAsync();
        tab.Comments.DraftText = "draft";

        _t.Dialogs.SaveAsAnswers.Enqueue(_t.Temp.File("copy.md"));
        await tab.SaveAsAsync(Ct);
        _time.Advance(CommentsPanelViewModel.EditDelay);
        await tab.Comments.WhenIdleAsync();

        Assert.Empty(tab.Comments.Open);
        Assert.Empty(page.Marks);
        Assert.Equal("draft", tab.Comments.DraftText);
        Assert.Single((await _store.ListAsync(path, Ct)).Comments);
    });

    // ---- marks, window, commands -------------------------------------------------------------------------------------

    [Fact]
    public Task A_page_that_comes_later_gets_the_marks() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment comment = await SeedAsync(path, "brown fox", "one");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        var second = new FakePage(tab);

        tab.PageLink = null;
        tab.PageLink = second;
        await tab.Comments.WhenIdleAsync();

        Assert.Equal([comment.Id], second.Marks.Select(m => m.Id));
    });

    [Fact]
    public Task An_activated_mark_opens_the_panel_at_its_comment() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        await SeedAsync(path, "brown fox", "one");
        ReviewComment two = await SeedAsync(path, "second paragraph", "two");
        (DocumentTabViewModel tab, _) = await OpenAsync();
        CommentFocusEventArgs? focus = null;
        bool openThen = false;
        tab.Comments.FocusRequested += (_, e) => (focus, openThen) = (e, _t.App.MostRecentWindow!.IsCommentsPanelOpen);

        tab.NoteCommentsActivated([two.Id]);

        Assert.True(openThen);
        Assert.Equal(two.Id, focus!.Item!.Id);
        Assert.True(focus.Enters);
    });

    [Fact]
    public Task The_panel_belongs_to_the_window_and_is_a_focus_region_between_history_and_activity() => _ui.RunAsync(async () =>
    {
        await OpenAsync();
        WindowViewModel window = _t.App.MostRecentWindow!;
        window.IsActivityPanelOpen = true;

        await _t.App.Commands.ExecuteAsync(CommandIds.ViewComments, cancellationToken: Ct);
        Assert.True(window.IsCommentsPanelOpen);
        IReadOnlyList<FocusRegion> regions = FocusRegions.Visible(FocusRegions.LayoutOf(window, pageLive: true, page: null));
        Assert.Equal([FocusRegion.Comments, FocusRegion.Activity], regions.TakeLast(2));

        await _t.App.Commands.ExecuteAsync(CommandIds.ViewComments, cancellationToken: Ct);
        Assert.False(window.IsCommentsPanelOpen);
    });

    [Fact]
    public void Add_comment_has_a_shortcut_of_its_own_and_the_page_may_invoke_it()
    {
        Assert.True(_t.App.Commands.TryGet(CommandIds.EditAddComment, out FolioCommand? add));
        Assert.Equal("Ctrl+Shift+Y", add!.DefaultGesture);
        Assert.Equal(1, _t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Shift+Y"));
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewComments, out FolioCommand? show));
        Assert.Null(show!.DefaultGesture);
    }

    [Fact]
    public Task Copy_open_comments_writes_plain_text_with_the_places_and_replies() => _ui.RunAsync(async () =>
    {
        string path = _t.Temp.Write("a.md", Text);
        ReviewComment one = await SeedAsync(path, "brown fox", "Which fox?\nTell me.");
        await _store.ReplyAsync(path, one.Id, "The red one.", Agent, cancellationToken: Ct);
        ReviewComment done = await SeedAsync(path, "third one", "done already");
        await _store.ResolveAsync(path, done.Id, CommentAuthor.You, Ct);
        (DocumentTabViewModel tab, _) = await OpenAsync();
        SetText(tab, "New\n" + Text);

        await _t.App.Commands.ExecuteAsync(CommandIds.EditCopyOpenComments, cancellationToken: Ct);

        string copied = _t.Clipboard.Text!.ReplaceLineEndings("\n");
        Assert.StartsWith($"Open review comments on {path} (1)\nThe document has unsaved changes", copied, StringComparison.Ordinal);
        Assert.Contains("\n1. Line 4\nPassage:\n> brown fox\nComment:\n  Which fox?\n  Tell me.\nReply from Agent (Claude), ", copied, StringComparison.Ordinal);
        Assert.Contains("\n  The red one.\n", copied, StringComparison.Ordinal);
        Assert.DoesNotContain("done already", copied, StringComparison.Ordinal);
        Assert.Equal("1 open comment copied.", tab.CommentNoticeText);

        _t.Clipboard.TextWriteFailure = new IOException("held");
        await _t.App.Commands.ExecuteAsync(CommandIds.EditCopyOpenComments, cancellationToken: Ct);
        Assert.Contains("Nothing was copied", tab.CommentNoticeText, StringComparison.Ordinal);
    });

    [Fact]
    public Task Without_open_comments_nothing_is_copied() => _ui.RunAsync(async () =>
    {
        (DocumentTabViewModel tab, _) = await OpenAsync();
        await _t.App.Commands.ExecuteAsync(CommandIds.EditCopyOpenComments, cancellationToken: Ct);
        Assert.Null(_t.Clipboard.Text);
        Assert.Equal("This document has no open comments.", tab.CommentNoticeText);
    });

    /// <summary>The editor page as the comments see it.</summary>
    private sealed class FakePage(DocumentTabViewModel tab) : IEditorPageLink
    {
        public Func<CommentPassage> Answer { get; set; } = () => new CommentPassage(CommentPassageStatus.NoSelection, EditPane.Editor);

        public IReadOnlyList<PlacedComment> Marks { get; private set; } = [];

        public int Sends { get; private set; }

        public void Select(CommentRange range) => Answer = () => new CommentPassage(CommentPassageStatus.Found, EditPane.Editor, tab.Document, range);

        public Task<CommentPassage> GetCommentPassageAsync(CancellationToken cancellationToken) => Task.FromResult(Answer());

        public bool SetCommentMarks(TextDocument document, IReadOnlyList<PlacedComment> comments)
        {
            if (document.Text != tab.Document.Text)
            {
                return false;
            }

            Sends++;
            Marks = comments;
            return true;
        }

        public Task<HistoryViewKind?> OpenVersionAsync(HistoryVersion version, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<HistoryViewKind?> OpenVersionDiffAsync(HistoryVersion older, HistoryVersion newer, bool differOnlyInEncoding, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void CloseHistoryView()
        {
        }

        public void CloseDiff()
        {
        }

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
