using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Comments;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;
using TextEdit = Folio.Core.Bridge.Protocol.TextEdit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Review comments over the bridge (folio-d64.6.2, ADR 0869), against a scripted page on a real <see cref="BridgeEndpoint"/>: the
/// passage comes with the text it is in, also while the person types; marks go out only for the text the page shows and come back
/// after the page was loaded again; only known comments can be activated. The page side is covered by Vitest and Playwright.
/// </summary>
public sealed class BridgeSessionCommentsTests : IAsyncDisposable
{
    private const string Marks = "comments.marks";

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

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

    private async Task StartAsync(string name = "notes.md", string text = "alpha\r\nbeta\r\n\r\ngamma\r\n", bool connect = true)
    {
        string path = Path.Combine(_dir.Path, name);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        if (connect)
        {
            await ConnectAsync();
        }
    }

    private async Task ConnectAsync()
    {
        await _page.ConnectAsync();
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private async Task<T> OnUiAsync<T>(Func<Task<T>> body)
    {
        T result = default!;
        await _ui.RunAsync(async () => result = await body());
        return result;
    }

    private Task<CommentPassage> PassageAsync() => OnUiAsync(() => Session.GetCommentPassageAsync(Ct));

    private Task<bool> SetMarksAsync(params PlacedComment[] comments) => OnUiAsync(() => Task.FromResult(Session.SetCommentMarks(Tab.Document, comments)));

    private Task TypeAsync(params TextEdit[] edits) => _page.TypeAsync(ChangeOrigin.User, edits);

    private Task UntilTextAsync(string lf) =>
        _ui.RunAsync(() => TestUiThread.UntilAsync(() => LfText.Of(Tab.Document) == lf, "the typed text to reach Core"));

    private static CommentsPassageResult At(long version, long startLine, long startColumn, long endLine, long endColumn, EditPane view = EditPane.Editor) => new()
    {
        Version = version,
        View = view,
        Range = new TextRange { StartLine = startLine, StartColumn = startColumn, EndLine = endLine, EndColumn = endColumn },
    };

    private static CommentsPassageResult No(long version, CommentPassageNone none) => new() { Version = version, View = EditPane.Preview, None = none };

    private static PlacedComment Placed(string id, int line, AnchorState state = AnchorState.Found, bool uncertain = false) =>
        new(id, new AnchorMatch(state, state == AnchorState.Lost ? null : new CommentRange(line, 1, line, 3), 0, 2, uncertain));

    [Fact]
    public async Task The_passage_comes_with_the_text_it_is_in()
    {
        await StartAsync();
        _page.PassageAnswer = (_, version) => At(version, 1, 3, 2, 5, EditPane.Preview);

        CommentPassage passage = await PassageAsync();

        Assert.Equal(CommentPassageStatus.Found, passage.Status);
        Assert.Equal(EditPane.Preview, passage.View);
        Assert.Equal(new CommentRange(1, 3, 2, 5), passage.Range);
        Assert.Equal(string.Empty, passage.Message);
        CommentAnchor? anchor = CommentAnchors.Create(passage.Document!.Text, passage.Range!.Value);
        Assert.Equal("pha\nbeta", anchor!.Quote);
    }

    [Fact]
    public async Task An_edit_the_page_has_already_made_is_in_the_text_of_the_passage()
    {
        await StartAsync();
        _page.PassageAnswer = (_, version) => At(version, 2, 1, 2, 5);
        await TypeAsync(BridgeTestPage.Edit(1, 1, 1, 1, "new\n"));

        CommentPassage passage = await PassageAsync();

        Assert.Equal("new\nalpha\nbeta\n\ngamma\n", LfText.Of(passage.Document!));
        Assert.Equal("alph", CommentAnchors.Create(passage.Document!.Text, passage.Range!.Value)!.Quote);
    }

    [Fact]
    public async Task A_page_that_is_still_rendering_or_answers_for_an_older_version_is_asked_again()
    {
        await StartAsync();
        _page.PassageAnswer = (asked, version) => asked switch
        {
            0 => No(version, CommentPassageNone.Pending),
            1 => At(version - 1, 1, 1, 1, 2),
            _ => At(version, 4, 1, 4, 6),
        };

        CommentPassage passage = await PassageAsync();

        Assert.Equal(new CommentRange(4, 1, 4, 6), passage.Range);
        Assert.Equal(3, _page.Count("comments.passage"));
    }

    [Theory]
    [InlineData(CommentPassageNone.NoSelection, CommentPassageStatus.NoSelection)]
    [InlineData(CommentPassageNone.EmptyLine, CommentPassageStatus.EmptyLine)]
    [InlineData(CommentPassageNone.NoSource, CommentPassageStatus.NoSource)]
    [InlineData(CommentPassageNone.NotSupported, CommentPassageStatus.NotSupported)]
    [InlineData(CommentPassageNone.DiffOpen, CommentPassageStatus.DiffOpen)]
    [InlineData(CommentPassageNone.VersionOpen, CommentPassageStatus.VersionOpen)]
    public async Task Without_a_passage_the_reason_can_be_shown(CommentPassageNone none, CommentPassageStatus expected)
    {
        await StartAsync();
        _page.PassageAnswer = (_, version) => No(version, none);

        CommentPassage passage = await PassageAsync();

        Assert.Equal(expected, passage.Status);
        Assert.Null(passage.Range);
        Assert.Null(passage.Document);
        Assert.NotEqual(string.Empty, passage.Message);
        Assert.Equal(1, _page.Count("comments.passage"));
    }

    [Theory]
    [InlineData(1, 1, 9, 1)] // a line that is not there
    [InlineData(1, 1, 1, 7)] // past the end of the line
    [InlineData(0, 1, 1, 2)]
    [InlineData(2, 1, 1, 1)] // reversed
    [InlineData(1, 2, 1, 2)] // empty
    [InlineData(1, 1, 4294967298, 1)]
    public async Task A_range_that_is_not_in_the_document_is_not_used(long startLine, long startColumn, long endLine, long endColumn)
    {
        await StartAsync();
        _page.PassageAnswer = (_, version) => At(version, startLine, startColumn, endLine, endColumn);

        CommentPassage passage = await PassageAsync();

        Assert.Equal(CommentPassageStatus.NotReady, passage.Status);
        Assert.Null(passage.Range);
    }

    [Fact]
    public async Task The_isolated_view_of_html_is_not_asked_but_its_source_view_is()
    {
        await StartAsync("page.html", "<p>one</p>\n");
        _page.PassageAnswer = (_, version) => At(version, 1, 1, 1, 4);

        await _ui.RunAsync(() =>
        {
            Tab.ViewMode = TabViewMode.Rendered;
            return Task.CompletedTask;
        });
        Assert.Equal(CommentPassageStatus.IsolatedView, (await PassageAsync()).Status);
        Assert.Equal(0, _page.Count("comments.passage"));

        await _ui.RunAsync(() =>
        {
            Tab.ViewMode = TabViewMode.Split;
            return Task.CompletedTask;
        });
        Assert.Equal(CommentPassageStatus.Found, (await PassageAsync()).Status);
    }

    [Fact]
    public async Task Without_a_loaded_page_there_is_no_passage()
    {
        await StartAsync(connect: false);
        Assert.Equal(CommentPassageStatus.NotReady, (await PassageAsync()).Status);
    }

    [Fact]
    public async Task Marks_go_to_the_page_with_the_version_and_without_what_cannot_be_shown()
    {
        await StartAsync();
        Assert.True(await SetMarksAsync(
            Placed("a", 1),
            Placed("b", 2, AnchorState.Changed, uncertain: true),
            Placed("lost", 1, AnchorState.Lost),
            Placed("outside", 9),
            Placed("a", 4)));
        await _page.WaitForAsync(Marks);

        CommentsMarksPayload sent = _page.LastEvent(BridgeMessages.CommentsMarks)!;
        Assert.Equal(Session.DocId, sent.DocId);
        Assert.Equal(Session.Version, sent.Version);
        Assert.Equal(
            [
                new CommentMark { Id = "a", Range = new TextRange { StartLine = 1, StartColumn = 1, EndLine = 1, EndColumn = 3 }, Kind = CommentMarkKind.Found, Uncertain = false },
                new CommentMark { Id = "b", Range = new TextRange { StartLine = 2, StartColumn = 1, EndLine = 2, EndColumn = 3 }, Kind = CommentMarkKind.Changed, Uncertain = true },
            ],
            sent.Marks);

        Assert.True(await SetMarksAsync());
        await _page.WaitForAsync(Marks, 2);
        Assert.Empty(_page.LastEvent(BridgeMessages.CommentsMarks)!.Marks);
    }

    [Fact]
    public async Task No_more_marks_than_the_limit_are_sent()
    {
        await StartAsync();
        await SetMarksAsync([.. Enumerable.Range(0, CommentLimits.MaxCommentsPerFile + 5).Select(i => Placed($"c{i}", 1))]);
        await _page.WaitForAsync(Marks);
        Assert.Equal(CommentLimits.MaxCommentsPerFile, _page.LastEvent(BridgeMessages.CommentsMarks)!.Marks.Count);
    }

    [Fact]
    public async Task Marks_for_a_text_the_tab_no_longer_holds_are_refused()
    {
        await StartAsync();
        TextDocument old = Tab.Document;
        await TypeAsync(BridgeTestPage.Edit(1, 1, 1, 1, "x"));
        await UntilTextAsync("xalpha\nbeta\n\ngamma\n");

        Assert.False(await OnUiAsync(() => Task.FromResult(Session.SetCommentMarks(old, [Placed("a", 1)]))));
        Assert.True(await SetMarksAsync(Placed("b", 1)));
        await _page.WaitForAsync(Marks);
        Assert.Equal(1, _page.Count(Marks));
        Assert.Equal("b", Assert.Single(_page.LastEvent(BridgeMessages.CommentsMarks)!.Marks).Id);
    }

    [Fact]
    public async Task Marks_given_before_the_page_is_ready_wait_for_it_and_come_back_after_a_reload_of_the_page()
    {
        await StartAsync(connect: false);
        Assert.True(await SetMarksAsync(Placed("a", 1)));
        await ConnectAsync();
        await _page.WaitForAsync(Marks);

        await _page.ConnectAsync(); // the page was loaded again
        await _page.WaitForAsync(Marks, 2);
        CommentsMarksPayload again = _page.LastEvent(BridgeMessages.CommentsMarks)!;
        Assert.Equal("a", Assert.Single(again.Marks).Id);
        Assert.Equal(_page.OpenPayloads.Last().Version, again.Version);
    }

    [Fact]
    public async Task After_a_reload_of_the_page_places_in_an_older_text_are_not_sent()
    {
        await StartAsync();
        await SetMarksAsync(Placed("a", 1));
        await _page.WaitForAsync(Marks);
        await TypeAsync(BridgeTestPage.Edit(1, 1, 1, 1, "x\n"));
        await UntilTextAsync("x\nalpha\nbeta\n\ngamma\n");

        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open", 2);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open again"));
        await SetMarksAsync(Placed("b", 2));
        await _page.WaitForAsync(Marks, 2);
        Assert.Equal(2, _page.Count(Marks)); // nothing between the first set and this one
        Assert.Equal("b", Assert.Single(_page.LastEvent(BridgeMessages.CommentsMarks)!.Marks).Id);
    }

    [Fact]
    public async Task Activating_a_mark_names_only_comments_that_were_marked()
    {
        await StartAsync();
        await SetMarksAsync(Placed("a", 1), Placed("b", 2));
        var seen = new List<string>();
        await _ui.RunAsync(() =>
        {
            Session.CommentsActivated += (_, e) => seen.Add(string.Join(",", e.Ids));
            return Task.CompletedTask;
        });

        await ActivateAsync(Session.DocId, "stranger");
        await ActivateAsync("another", "a");
        await ActivateAsync(Session.DocId, "b", "stranger", "a", "b");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => seen.Count > 0, "the activation"));
        Assert.Equal(["b,a"], seen);
    }

    private Task ActivateAsync(string docId, params string[] ids) =>
        _page.SendEventAsync(BridgeMessages.CommentsActivated, new CommentsActivatedPayload { DocId = docId, Ids = ids });
}
