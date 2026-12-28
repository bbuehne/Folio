using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// The Edit menu over the bridge (folio-tdo, ADR 0851), against a scripted page on a real <see cref="BridgeEndpoint"/>: the page's
/// <c>view.state.edit</c> reaches the tab, Copy and Cut put the page's text on the clipboard (Cut deletes only after the clipboard took
/// it, and only the text it holds), Paste sends the clipboard's text, a selection in the rendered Markdown copies as rich text, and a
/// clipboard that cannot be read or written is reported with the document unchanged. The page side is covered by Vitest and Playwright.
/// </summary>
public sealed class BridgeSessionEditTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeClipboard _clipboard = new();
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

    private async Task StartAsync(string name = "notes.md", string text = "alpha\nbeta\n")
    {
        string path = Path.Combine(_dir.Path, name);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US", _clipboard);
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private Task RunAsync(EditCommand command) => _ui.RunAsync(() => Session.RunEditAsync(command, Ct));

    private Task ReportAsync(EditorEditState? edit) => _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload
    {
        DocId = Session.DocId,
        State = new EditorViewState
        {
            Cursor = new Position { Line = 1, Column = 1 },
            Selections = [],
            FirstVisibleLine = 1,
            ScrollTop = 0,
            Zoom = 1,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        },
        Edit = edit,
    });

    [Fact]
    public async Task The_page_edit_state_reaches_the_tab_and_a_new_page_load_clears_it()
    {
        await StartAsync();
        var state = new EditorEditState { Pane = EditPane.Editor, CanUndo = true, CanRedo = false, ReadOnly = false, HasSelection = true };
        await ReportAsync(state);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.PageEditState is not null, "the edit state"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(state, Tab.PageEditState);
            Assert.True(Tab.CanRunEdit(EditCommand.Undo));
            Assert.False(Tab.CanRunEdit(EditCommand.Redo));
            return Task.CompletedTask;
        });

        await _page.ConnectAsync(); // the page reloaded: its new load reports again once it shows the document
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.PageEditState is null, "the edit state to be cleared"));
    }

    [Fact]
    public async Task A_view_state_without_edit_from_an_older_page_leaves_the_commands_off()
    {
        await StartAsync();
        await ReportAsync(new EditorEditState { Pane = EditPane.Editor, CanUndo = false, CanRedo = false, ReadOnly = false, HasSelection = false });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.PageEditState is not null, "the edit state"));
        await ReportAsync(null); // a view.state as an M1 page sends it
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.PageEditState is null, "the edit state to be cleared"));
        await _ui.RunAsync(() =>
        {
            Assert.False(Tab.CanRunEdit(EditCommand.Copy));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Text_typed_before_the_page_was_ready_goes_to_the_editor_and_not_through_the_clipboard()
    {
        await StartAsync();
        _page.EditAnswer = _ => new EditorEditResult { Target = EditTarget.Editor };

        await _ui.RunAsync(async () => Assert.True(await Session.TypeAsync("# Hi\n", Ct)));

        EditorEditPayload request = Assert.Single(_page.EditRequests);
        Assert.Equal((EditCommand.Type, "# Hi\n", Session.DocId), (request.Command, request.Text, request.DocId));
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task Typed_text_that_the_page_does_not_take_is_reported_to_the_caller()
    {
        await StartAsync();
        _page.EditAnswer = _ => new EditorEditResult { Target = EditTarget.None };

        await _ui.RunAsync(async () => Assert.False(await Session.TypeAsync("x", Ct)));
        await _ui.RunAsync(async () => Assert.False(await Session.TypeAsync(string.Empty, Ct)));

        Assert.Single(_page.EditRequests); // nothing is sent for no text
    }

    [Fact]
    public async Task Copy_puts_the_page_text_on_the_clipboard()
    {
        await StartAsync();
        _page.EditAnswer = p => new EditorEditResult { Target = EditTarget.Editor, Text = p.Command == EditCommand.Copy ? "alpha\r\n" : null };

        await RunAsync(EditCommand.Copy);

        EditorEditPayload request = Assert.Single(_page.EditRequests);
        Assert.Equal(EditCommand.Copy, request.Command);
        Assert.Equal(Session.DocId, request.DocId);
        Assert.Equal("alpha\r\n", _clipboard.Text);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Copy_of_a_rendered_markdown_selection_is_copy_as_rich_text_quietly()
    {
        await StartAsync();
        _page.EditAnswer = _ => new EditorEditResult { Target = EditTarget.Preview, RichCopy = true };

        await RunAsync(EditCommand.Copy);

        Assert.Single(_page.RichSelectionRequests); // the rich copy path asked for the selection
        Assert.Empty(_dialogs.Errors); // the page's answer was empty: quiet, as Ctrl+C in the rendered view
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task Cut_copies_first_then_cuts_only_the_text_on_the_clipboard()
    {
        await StartAsync();
        _page.EditAnswer = p => new EditorEditResult { Target = EditTarget.Editor, Text = p.Command == EditCommand.Copy ? "beta" : null };

        await RunAsync(EditCommand.Cut);

        EditorEditPayload[] requests = [.. _page.EditRequests];
        Assert.Equal([EditCommand.Copy, EditCommand.Cut], requests.Select(r => r.Command));
        Assert.Equal("beta", requests[1].ExpectText);
        Assert.Equal("beta", _clipboard.Text);
    }

    [Fact]
    public async Task Cut_with_a_clipboard_that_refuses_the_text_deletes_nothing_and_says_so()
    {
        await StartAsync();
        _page.EditAnswer = _ => new EditorEditResult { Target = EditTarget.Editor, Text = "beta" };
        _clipboard.TextWriteFailure = new Shell.ClipboardUnavailableException("The clipboard is held by another program.");

        await RunAsync(EditCommand.Cut);

        Assert.Equal(EditCommand.Copy, Assert.Single(_page.EditRequests).Command); // no cut request
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not cut", title);
        Assert.Contains("not changed", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cut_in_the_rendered_view_or_with_nothing_to_copy_does_nothing()
    {
        await StartAsync();
        _page.EditAnswer = _ => new EditorEditResult { Target = EditTarget.Preview, Text = "x" };
        await RunAsync(EditCommand.Cut);
        Assert.Single(_page.EditRequests);
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task Paste_sends_the_clipboard_text_to_the_page()
    {
        await StartAsync();
        _clipboard.Hold("one\r\ntwo");

        await RunAsync(EditCommand.Paste);

        EditorEditPayload request = Assert.Single(_page.EditRequests);
        Assert.Equal(EditCommand.Paste, request.Command);
        Assert.Equal("one\r\ntwo", request.Text);
    }

    [Fact]
    public async Task Paste_of_an_empty_clipboard_sends_nothing_and_an_unreadable_one_says_so()
    {
        await StartAsync();
        await RunAsync(EditCommand.Paste);
        Assert.Empty(_page.EditRequests);

        _clipboard.TextReadFailure = new Shell.ClipboardUnavailableException("The clipboard is held by another program.");
        await RunAsync(EditCommand.Paste);
        Assert.Empty(_page.EditRequests);
        Assert.Equal("Could not paste", Assert.Single(_dialogs.Errors).Title);
    }

    [Theory]
    [InlineData(EditCommand.Undo)]
    [InlineData(EditCommand.Redo)]
    [InlineData(EditCommand.SelectAll)]
    public async Task Undo_redo_and_select_all_are_sent_as_they_are(EditCommand command)
    {
        await StartAsync();
        await RunAsync(command);
        EditorEditPayload request = Assert.Single(_page.EditRequests);
        Assert.Equal(command, request.Command);
        Assert.Null(request.Text);
        Assert.Null(_clipboard.Text);
    }
}
