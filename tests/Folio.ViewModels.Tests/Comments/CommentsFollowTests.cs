using Folio.Core.Comments;
using Folio.Core.Documents;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Tests.Editor;
using Xunit;

namespace Folio.ViewModels.Tests.Comments;

/// <summary>The comments folder followed through the app's change monitor, and Delete all comments in Settings (folio-d64.6.3).</summary>
public sealed class CommentsFollowTests : IDisposable
{
    /// <summary>The monitor reports on its own threads; the models belong to one thread, as in the app.</summary>
    private readonly TestUiThread _ui = new();
    private readonly TestApp _t;
    private readonly SettingsHarness _settings = new();

    public CommentsFollowTests() => _t = new TestApp(dispatcher: _ui);

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
        _ui.Dispose();
    }

    [Fact]
    public Task What_another_process_writes_appears_although_the_folder_did_not_exist() => _ui.RunAsync(async () =>
    {
        const string text = "one\ntwo\n";
        string path = _t.Temp.Write("a.md", text);
        string folder = _t.Temp.File("comments");
        using var monitor = new FileChangeMonitor();
        _t.App.AttachChangeMonitor(monitor);
        _t.App.AttachComments(new CommentStore(folder));
        DocumentTabViewModel tab = (await _t.App.NewWindow().OpenDocumentAsync(path, TestToken.Ct)).Tab!;
        await tab.Comments.WhenIdleAsync();
        Assert.False(Directory.Exists(folder)); // looking for comments makes no folder

        var other = new CommentStore(folder); // as "folio mcp" has its own
        CommentAnchor anchor = CommentAnchors.Create(text, new CommentRange(2, 1, 2, 4))!;
        ReviewComment comment = (await other.AddAsync(path, anchor, "hello", [], TestToken.Ct)).Comment!;
        await Until(() => tab.Comments.Open.Count == 1, "the comment");

        await other.ReplyAsync(path, comment.Id, "Done.", new CommentAuthor(CommentAuthorKind.Agent, "Claude"), cancellationToken: TestToken.Ct);
        await Until(() => tab.CommentNoticeText.Length > 0, "the notice of the reply");
        await tab.Comments.WhenIdleAsync();
        Assert.Equal("Agent (Claude) replied to your comment \"hello\".", tab.CommentNoticeText);
    });

    [Fact]
    public Task What_was_written_before_the_watch_had_its_first_listing_is_read_once_the_listing_is_done() => _ui.RunAsync(async () =>
    {
        const string text = "one\ntwo\n";
        string path = _t.Temp.Write("a.md", text);
        string folder = _t.Temp.File("comments");
        var listed = new TaskCompletionSource();
        using var source = new FakeFolderChangeSource { ChildrenListed = listed.Task };
        _t.App.AttachChangeMonitor(source);
        _t.App.AttachComments(new CommentStore(folder));
        DocumentTabViewModel tab = (await _t.App.NewWindow().OpenDocumentAsync(path, TestToken.Ct)).Tab!;
        await tab.Comments.WhenIdleAsync();

        CommentAnchor anchor = CommentAnchors.Create(text, new CommentRange(2, 1, 2, 4))!;
        await new CommentStore(folder).AddAsync(path, anchor, "hello", [], TestToken.Ct);
        await tab.Comments.WhenIdleAsync();
        Assert.Empty(tab.Comments.Open); // it is in the listing, so no change is ever reported for it

        listed.SetResult();
        await Until(() => tab.Comments.Open.Count == 1, "the comment");
    });

    [Fact]
    public Task On_a_tab_that_holds_updates_the_places_stay_with_the_shown_text() => _ui.RunAsync(async () =>
    {
        const string text = "The first line opens the document.\nThe second line is the one to comment on.\nThe third line closes the document.\n";
        string path = _t.Temp.Write("a.md", text);
        using var monitor = new FileChangeMonitor();
        _t.App.AttachChangeMonitor(monitor);
        _t.App.AttachComments(new CommentStore(_t.Temp.File("comments")));
        CommentAnchor anchor = CommentAnchors.Create(text, new CommentRange(2, 1, 2, 42))!;
        await _t.App.Comments!.Store.AddAsync(path, anchor, "hello", [], TestToken.Ct);
        DocumentTabViewModel tab = (await _t.App.NewWindow().OpenDocumentAsync(path, TestToken.Ct)).Tab!;
        await tab.Comments.WhenIdleAsync();
        Assert.Equal("Line 2", Assert.Single(tab.Comments.Open).StateText);

        tab.SetHold(true);
        await File.WriteAllTextAsync(path, "A new line.\n" + text, TestToken.Ct);
        await Until(() => tab.ExternalChange.HasNotice, "the waiting change");
        await tab.Comments.WhenIdleAsync();
        Assert.Equal("Line 2", Assert.Single(tab.Comments.Open).StateText);

        tab.SetHold(false);
        await Until(() => tab.Comments.Open.Single().StateText == "Line 3", "the place in the newest version");
    });

    private static async Task Until(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(20, TestToken.Ct);
        }
    }

    [Theory]
    [InlineData(CommentStatus.Done, 0, "There were no comments.")]
    [InlineData(CommentStatus.Done, 1, "The comments of 1 file were deleted.")]
    [InlineData(CommentStatus.Done, 3, "The comments of 3 files were deleted.")]
    [InlineData(CommentStatus.Failed, 1, "why")]
    public Task Delete_all_comments_asks_says_what_goes_and_how_it_ended(CommentStatus status, int files, string expected) => _ui.RunAsync(async () =>
    {
        int calls = 0;
        using var settings = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs, services: new SettingsWindowServices
        {
            DeleteAllComments = () =>
            {
                calls++;
                return Task.FromResult(new CommentDeleteAllResult(status, files, 0, status == CommentStatus.Done ? null : "why"));
            },
        });
        Assert.True(settings.Rows["#commentsStorage"].IsVisible);

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await settings.DeleteAllCommentsCommand.ExecuteAsync(null);
        Assert.Equal(0, calls);
        Assert.Contains("open now lose their comments and marks", _t.Dialogs.Confirms[^1].Message, StringComparison.Ordinal);
        Assert.Contains("Your files are not changed", _t.Dialogs.Confirms[^1].Message, StringComparison.Ordinal);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await settings.DeleteAllCommentsCommand.ExecuteAsync(null);
        Assert.Equal(1, calls);
        Assert.Equal(expected, settings.CommentsStatusText);
    });

    [Fact]
    public void Without_comments_the_card_is_hidden()
    {
        using var settings = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs);
        Assert.False(settings.Rows["#commentsStorage"].IsVisible);
        Assert.False(settings.DeleteAllCommentsCommand.CanExecute(null));
    }
}
