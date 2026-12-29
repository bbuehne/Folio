using Xunit;
using System.Text;
using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using DocumentEdit = Folio.Core.Documents.TextEdit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// <see cref="BridgeSession"/> against a scripted page over a real <see cref="BridgeEndpoint"/> (ADR 0132): edit
/// batches, host-origin echoes, the pre-save flush check, resync, view state, reveal, commands and render-complete.
/// </summary>
public sealed class BridgeSessionTests : IAsyncDisposable
{
    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private readonly List<string> _executed = [];
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;

    public BridgeSessionTests()
    {
        _commands.Register(new FolioCommand("file.save", "Save", "File", "Ctrl+S", (_, _) =>
        {
            _executed.Add("file.save");
            return Task.CompletedTask;
        }));
        _commands.Register(new FolioCommand("tab.next", "Next Tab", "Tab", "Ctrl+Tab", (_, _) => Task.CompletedTask));
        foreach (string id in new[] { "test.noShortcut", CommandIds.MarkdownCopyRichText, CommandIds.EditAddComment, CommandIds.ViewRaw })
        {
            _commands.Register(new FolioCommand(id, id, "Test", null, (_, _) =>
            {
                _executed.Add(id);
                return Task.CompletedTask;
            }));
        }
    }

    private DocumentTabViewModel Tab => _tab!;

    private BridgeSession Session => _session!;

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

    /// <summary>A tab for a file with <paramref name="bytes"/>, a session attached like the WPF host does it, and a connected page.</summary>
    private async Task StartAsync(string bytes, Action<DocumentTabViewModel>? configure = null, string fileName = "doc.md")
    {
        string path = Path.Combine(_dir.Path, fileName);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(bytes), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            configure?.Invoke(_tab);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US");
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenAsync();
            return Task.CompletedTask;
        });
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    /// <summary>What EditorWebView does after each handshake.</summary>
    private async Task OpenAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private string FileText() => Encoding.UTF8.GetString(File.ReadAllBytes(Tab.FilePath!));

    /// <summary>
    /// Waits until the host took the page's echo of a host edit sent when Core was at <paramref name="before"/>. The host's
    /// version moves only on that echo (or the reply), and the page's only when it applies the edit, so until then both still
    /// equal <paramref name="before"/>: "Session.Version == _page.Version" alone holds before the page applied anything
    /// (folio-efz).
    /// </summary>
    private Task WaitForHostEchoAsync(long before) =>
        _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version > before && Session.Version == _page.Version, "the host echo"));

    [Fact]
    public async Task Hello_carries_forwarded_shortcuts_and_doc_open_carries_Core_text_with_the_eol_rule()
    {
        await StartAsync("# Title\r\nbody\r\n");
        DocOpenPayload open = Assert.Single(_page.OpenPayloads);
        Assert.Equal("# Title\r\nbody\r\n", open.Content);
        Assert.Equal(EolKind.Crlf, open.NewLineEol);
        Assert.Equal("markdown", open.LanguageId);
        Assert.Equal(Session.DocId, open.DocId);
        Assert.False(open.ReadOnly);

        HelloResult hello = await _page.ConnectAsync(); // a reload: new handshake, new doc.open
        Assert.Contains(hello.ForwardedShortcuts, s => s.Chord == "Ctrl+KeyS" && s.CommandId == "file.save");
        Assert.Contains(hello.ForwardedShortcuts, s => s.Chord == "Ctrl+Tab" && s.CommandId == "tab.next");
        Assert.Equal("en-US", hello.Locale);
        await _page.WaitForAsync("doc.open", 2);
        Assert.True(_page.OpenPayloads.Last().Version > open.Version);
    }

    [Fact]
    public async Task A_cr_dominant_document_opens_as_lf()
    {
        await StartAsync("a\rb\rc");
        Assert.Equal(EolKind.Lf, Assert.Single(_page.OpenPayloads).NewLineEol);
    }

    [Fact]
    public async Task Each_doc_changed_is_one_batch_and_new_lines_get_the_dominant_eol()
    {
        await StartAsync("one\r\ntwo\r\nthree\r\n");
        // One Monaco event with two changes, end of document first (ADR 0049).
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(3, 6, 3, 6, "!"), BridgeTestPage.Edit(1, 4, 1, 4, "\nnew"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == _page.Version, "the edit to reach Core"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal("one\r\nnew\r\ntwo\r\nthree!\r\n", Tab.Document.Text);
            Assert.True(Tab.IsDirty);
            return Task.CompletedTask;
        });

        await _page.TypeAsync(ChangeOrigin.Undo, BridgeTestPage.Edit(4, 6, 4, 7, ""));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == _page.Version, "the undo to reach Core"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal("one\r\nnew\r\ntwo\r\nthree\r\n", Tab.Document.Text);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task An_edit_on_an_unexpected_base_version_reloads_the_page_from_Core()
    {
        await StartAsync("abc");
        await _page.SendEventAsync(BridgeMessages.DocChanged, new DocChangedPayload
        {
            DocId = Session.DocId, BaseVersion = _page.Version + 5, Version = _page.Version + 6, AltVersionId = 0,
            Changes = [BridgeTestPage.Edit(1, 1, 1, 1, "X")], Origin = ChangeOrigin.User,
        });
        await _page.WaitForAsync("doc.open", 2);
        await _ui.RunAsync(() =>
        {
            Assert.Equal("abc", Tab.Document.Text);
            return Task.CompletedTask;
        });
        Assert.Equal("abc", _page.Text);
    }

    [Fact]
    public async Task Revert_sends_only_the_changed_lines_and_the_host_echo_is_not_applied_again()
    {
        await StartAsync("keep 1\r\nkeep 2\r\nold\r\nkeep 3\r\n");
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(3, 1, 3, 4, "user"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == _page.Version, "the edit"));

        _dialogs.ConfirmAnswers.Enqueue(true);
        long before = 0;
        await _ui.RunAsync(async () =>
        {
            before = Session.Version;
            Assert.True(await Tab.RevertAsync());
        });
        await _page.WaitForAsync("doc.applyEdits");
        await WaitForHostEchoAsync(before);

        DocApplyEditsPayload applied = _page.Received.Where(e => e.Type == "doc.applyEdits").Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocApplyEditsPayload)!).Single();
        Assert.Equal(ApplyEditsReason.Revert, applied.Reason);
        Folio.Core.Bridge.Protocol.TextEdit edit = Assert.Single(applied.Edits);
        Assert.Equal(3, edit.Range.StartLine);
        Assert.Equal(3, edit.Range.EndLine);
        Assert.Equal("keep 1\nkeep 2\nold\nkeep 3\n", _page.Text);
        await _ui.RunAsync(() =>
        {
            Assert.Equal("keep 1\r\nkeep 2\r\nold\r\nkeep 3\r\n", Tab.Document.Text); // CRLF kept: the echo text was not applied
            Assert.False(Tab.IsDirty);
            Assert.Equal(1, _page.Count("doc.open"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Save_flushes_first_and_writes_byte_exact_when_the_hashes_match()
    {
        await StartAsync("﻿line 1\r\nline 2\nline 3\r\n");
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(2, 7, 2, 7, " edited"));
        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsync()));
        Assert.Equal(1, _page.Count("doc.flush"));
        Assert.Equal("﻿line 1\r\nline 2 edited\nline 3\r\n", FileText());
        await _ui.RunAsync(() =>
        {
            Assert.False(Tab.IsDirty);
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("doc.saved");
        Assert.Equal(_page.Version, _page.LastEvent(BridgeMessages.DocSaved)!.Version);
    }

    [Fact]
    public async Task A_flush_brings_in_edits_the_page_sent_just_before_it()
    {
        await StartAsync("abc\n");
        Task typed = _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 4, 1, 4, "d"));
        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsync()));
        await typed;
        Assert.Equal("abcd\n", FileText());
    }

    [Fact]
    public async Task A_flush_hash_mismatch_blocks_the_save_takes_the_editor_text_and_shows_an_error()
    {
        await StartAsync("keep\r\nsame\r\nlast\r\n");
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 5, 1, 5, "!"));
        _page.ChangeSilently("keep!\nchanged\nlast\n"); // the page diverged without an event

        await _ui.RunAsync(async () => Assert.False(await Tab.SaveAsync()));
        Assert.Equal("keep\r\nsame\r\nlast\r\n", FileText()); // nothing written
        Assert.Single(_dialogs.Errors);
        Assert.Equal(1, _page.Count("doc.getText"));
        await _ui.RunAsync(() =>
        {
            // The editor's text won; untouched lines kept CRLF, the changed line got the dominant EOL.
            Assert.Equal("keep!\r\nchanged\r\nlast\r\n", Tab.Document.Text);
            return Task.CompletedTask;
        });

        await _ui.RunAsync(async () => Assert.True(await Tab.SaveAsync()));
        Assert.Equal("keep!\r\nchanged\r\nlast\r\n", FileText());
    }

    [Fact]
    public async Task A_page_that_reports_a_wrong_hash_never_gets_saved()
    {
        await StartAsync("text\n");
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 1, 1, 1, "more "));
        _page.FlushHashOverride = new string('0', 64);
        await _ui.RunAsync(async () => Assert.False(await Tab.SaveAsync()));
        Assert.Equal("text\n", FileText());
        Assert.NotEmpty(_dialogs.Errors);
    }

    [Fact]
    public async Task View_state_goes_to_the_tab_and_is_restored_into_doc_open()
    {
        await StartAsync("a\nb\nc\nd\n");
        var state = new EditorViewState
        {
            Cursor = new Position { Line = 3, Column = 2 },
            Selections = [new Selection { Anchor = new Position { Line = 3, Column = 1 }, Active = new Position { Line = 3, Column = 2 } }],
            FirstVisibleLine = 2,
            ScrollTop = 19,
            Zoom = 1.5,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        };
        await _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload { DocId = Session.DocId, State = state });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.ViewState.CaretLine == 3, "the view state"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(2, Tab.ViewState.CaretColumn);
            Assert.Equal(2, Tab.ViewState.FirstVisibleLine);
            return Task.CompletedTask;
        });

        await _page.ConnectAsync(); // reload: the state comes back exactly
        await _page.WaitForAsync("doc.open", 2);
        EditorViewState restored = _page.OpenPayloads.Last().ViewState!;
        Assert.Equal(19, restored.ScrollTop);
        Assert.Equal(1.5, restored.Zoom);
        Assert.Equal(3, restored.Cursor.Line);
    }

    [Fact]
    public async Task The_first_view_state_after_open_gives_the_tab_a_caret_so_the_status_bar_shows_Ln_Col()
    {
        // The status bar's "Ln {CaretLine}, Col {CaretColumn}" is bound to Tab.ViewState and hidden while CaretLine is null
        // (MainWindow.xaml, StatusPosition). The page sends one view.state when the document finishes opening (folio-72m.26).
        await StartAsync("a\nb\n");
        await _ui.RunAsync(() =>
        {
            Assert.Null(Tab.ViewState.CaretLine);
            return Task.CompletedTask;
        });

        var caret = new Position { Line = 1, Column = 1 };
        var state = new EditorViewState
        {
            Cursor = caret,
            Selections = [new Selection { Anchor = caret, Active = caret }],
            FirstVisibleLine = 1,
            ScrollTop = 0,
            Zoom = 1,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        };
        await _page.SendEventAsync(BridgeMessages.ViewState, new ViewStatePayload { DocId = Session.DocId, State = state });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.ViewState.CaretLine == 1, "the first view state"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(1, Tab.ViewState.CaretColumn);
            Assert.Equal(1, Tab.ViewState.FirstVisibleLine);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Restored_caret_without_a_blob_becomes_a_view_state()
    {
        await StartAsync("a\nb\n", tab => tab.ViewState = new TabViewState { CaretLine = 2, CaretColumn = 2, FirstVisibleLine = 1 });
        EditorViewState state = Assert.Single(_page.OpenPayloads).ViewState!;
        Assert.Equal(2, state.Cursor.Line);
        Assert.Equal(2, state.Selections[0].Active.Column);
    }

    [Fact]
    public async Task Pending_reveal_line_is_sent_after_open_and_cleared()
    {
        await StartAsync("1\n2\n3\n4\n", tab => tab.PendingRevealLine = 3);
        await _page.WaitForAsync("view.reveal");
        Assert.Equal(3, _page.LastEvent(BridgeMessages.ViewReveal)!.Line);
        await _ui.RunAsync(() =>
        {
            Assert.Null(Tab.PendingRevealLine);
            Tab.PendingRevealLine = 4; // later, e.g. a second open request for the same file
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.reveal", 2);
        Assert.Equal(4, _page.LastEvent(BridgeMessages.ViewReveal)!.Line);
    }

    [Fact]
    public async Task A_requested_reveal_sends_line_and_column_and_a_repeat_of_the_same_position_is_sent_again()
    {
        // Find in Files (folio-y2u.6, ADR 0506): RequestReveal carries the match column; --line (PendingRevealLine) has none.
        await StartAsync("1\n2\nab needle\n4\n", tab => tab.RequestReveal(3, 4));
        await _page.WaitForAsync("view.reveal");
        ViewRevealPayload first = _page.LastEvent(BridgeMessages.ViewReveal)!;
        Assert.Equal((3L, 4L), (first.Line, first.Column));
        await _ui.RunAsync(() =>
        {
            Assert.Null(Tab.PendingRevealLine);
            Assert.Null(Tab.PendingRevealColumn);
            Tab.RequestReveal(3, 4); // the same match activated again (the user scrolled away meanwhile)
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.reveal", 2);
        Assert.Equal((3L, 4L), (_page.LastEvent(BridgeMessages.ViewReveal)!.Line, _page.LastEvent(BridgeMessages.ViewReveal)!.Column));
        await _ui.RunAsync(() =>
        {
            Tab.PendingRevealLine = 2; // --line: no column
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.reveal", 3);
        Assert.Null(_page.LastEvent(BridgeMessages.ViewReveal)!.Column);
    }

    [Fact]
    public async Task A_requested_range_reveal_sends_the_end_and_a_later_caret_reveal_does_not()
    {
        // folio-y2u.11, ADR 0532: a Find in Files match selects its whole range through view.reveal's optional end.
        await StartAsync("1\n2\nab needle\n4\n", tab => tab.RequestReveal(3, 4, 3, 10));
        await _page.WaitForAsync("view.reveal");
        ViewRevealPayload first = _page.LastEvent(BridgeMessages.ViewReveal)!;
        Assert.Equal((3L, 4L, 3L, 10L), (first.Line, first.Column, first.EndLine, first.EndColumn));
        await _ui.RunAsync(() =>
        {
            Assert.Null(Tab.PendingRevealLine);
            Assert.Null(Tab.PendingRevealEnd); // cleared with the line
            Tab.RequestReveal(2, 1); // a caret-only reveal carries no end
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.reveal", 2);
        ViewRevealPayload second = _page.LastEvent(BridgeMessages.ViewReveal)!;
        Assert.Equal((2L, 1L), (second.Line, second.Column));
        Assert.Null(second.EndLine);
        Assert.Null(second.EndColumn);
        await _ui.RunAsync(() =>
        {
            Tab.RequestReveal(1, 1, 3, 3); // a multi-line range
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.reveal", 3);
        ViewRevealPayload third = _page.LastEvent(BridgeMessages.ViewReveal)!;
        Assert.Equal((1L, 1L, 3L, 3L), (third.Line, third.Column, third.EndLine, third.EndColumn));
    }

    [Fact]
    public async Task A_raw_tab_gets_raw_after_open_and_a_mode_change_sends_view_setMode()
    {
        // Raw is sent too: the page keeps its mode across a doc.open of the same page, so a tab switched back to raw
        // while a reopen was in flight would otherwise stay rendered.
        await StartAsync("# T\n");
        await _page.WaitForAsync("view.setMode");
        Assert.Equal(ViewMode.Raw, _page.LastEvent(BridgeMessages.ViewSetMode)!.Mode);

        await _ui.RunAsync(() =>
        {
            Tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.setMode", 2);
        ViewSetModePayload split = _page.LastEvent(BridgeMessages.ViewSetMode)!;
        Assert.Equal(Session.DocId, split.DocId);
        Assert.Equal(ViewMode.Split, split.Mode);

        await _ui.RunAsync(() =>
        {
            Tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered;
            Tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.setMode", 4);
        Assert.Equal(ViewMode.Raw, _page.LastEvent(BridgeMessages.ViewSetMode)!.Mode);
    }

    [Fact]
    public async Task A_restored_non_raw_tab_sends_its_mode_right_after_the_document_opens()
    {
        await StartAsync("# T\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered);
        await _page.WaitForAsync("view.setMode");
        Assert.Equal(ViewMode.Rendered, _page.LastEvent(BridgeMessages.ViewSetMode)!.Mode);
    }

    [Fact]
    public async Task An_html_tab_keeps_its_editor_page_in_raw_whatever_the_tab_mode()
    {
        // The rendered view of HTML is the isolated WebView2 beside the page (SPEC 5.6, ADR 0406), never the page's own preview.
        await StartAsync("<p>x</p>\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered, fileName: "page.html");
        await _page.WaitForAsync("view.setMode");
        Assert.Equal(ViewMode.Raw, _page.LastEvent(BridgeMessages.ViewSetMode)!.Mode);

        await _ui.RunAsync(() =>
        {
            Tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.setMode", 2);
        Assert.Equal(ViewMode.Raw, _page.LastEvent(BridgeMessages.ViewSetMode)!.Mode);
    }

    [Fact]
    public async Task View_revealPreview_from_the_page_reaches_the_html_tab_and_bad_ones_are_dropped()
    {
        // folio-y2u.7, ADR 0533: the page's outline names an HTML heading by its position; the tab hands it to the isolated view.
        await StartAsync("<h1>A</h1>\n<h2>B</h2>\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split, fileName: "page.html");
        var seen = new List<(int Index, int Line)>();
        await _ui.RunAsync(() =>
        {
            Tab.PreviewHeadingRevealRequested += (_, e) => seen.Add((e.HeadingIndex, e.Line));
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.ViewRevealPreview, new ViewRevealPreviewPayload { DocId = "other", HeadingIndex = 0, Line = 1 });
        await _page.SendEventAsync(BridgeMessages.ViewRevealPreview, new ViewRevealPreviewPayload { DocId = Session.DocId, HeadingIndex = -1, Line = 1 });
        await _page.SendEventAsync(BridgeMessages.ViewRevealPreview, new ViewRevealPreviewPayload { DocId = Session.DocId, HeadingIndex = 1L << 40, Line = 1 });
        await _page.SendEventAsync(BridgeMessages.ViewRevealPreview, new ViewRevealPreviewPayload { DocId = Session.DocId, HeadingIndex = 0, Line = 0 });
        await _page.SendEventAsync(BridgeMessages.ViewRevealPreview, new ViewRevealPreviewPayload { DocId = Session.DocId, HeadingIndex = 1, Line = 2 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => seen.Count > 0, "the heading reveal"));
        Assert.Equal([(1, 2)], seen); // events arrive in order, so the four bad ones were dropped before it
    }

    [Fact]
    public async Task Toggle_outline_sends_view_toggleOutline_with_the_requested_state()
    {
        // folio-y2u.7, ADR 0534: View > Outline. An HTML tab in Rendered switches to Split and asks to open the panel.
        await StartAsync("<h1>A</h1>\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered, fileName: "page.html");
        await _ui.RunAsync(() =>
        {
            Tab.ToggleOutline();
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.toggleOutline");
        ViewToggleOutlinePayload first = _page.LastEvent(BridgeMessages.ViewToggleOutline)!;
        Assert.Equal((Session.DocId, (bool?)true), (first.DocId, first.Open));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(Folio.ViewModels.Documents.ViewMode.Split, Tab.ViewMode);
            Tab.ToggleOutline();
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("view.toggleOutline", 2);
        Assert.Null(_page.LastEvent(BridgeMessages.ViewToggleOutline)!.Open);
    }

    [Fact]
    public async Task Command_invoke_runs_the_registry_command()
    {
        await StartAsync("x");
        await _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = "file.save" });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _executed.Count == 1, "the command"));
    }

    [Fact]
    public async Task Command_invoke_runs_only_what_the_page_sends()
    {
        await StartAsync("x");
        await _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = "test.noShortcut" });
        await _page.SendEventAsync(BridgeMessages.CommandInvoke,
            new CommandInvokePayload { CommandId = "file.save", Args = new Dictionary<string, string> { ["path"] = "other" } });
        await _page.SendEventAsync(BridgeMessages.CommandInvoke,
            new CommandInvokePayload { CommandId = "file.save", Args = new Dictionary<string, string> { ["from"] = "page" } });
        await _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = CommandIds.EditAddComment }); // its context menus, whatever its shortcut is
        await _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = CommandIds.ViewRaw }); // its note for typing in Rendered (ADR 0908)
        await _page.SendEventAsync(BridgeMessages.CommandInvoke, new CommandInvokePayload { CommandId = CommandIds.MarkdownCopyRichText });

        // In order: once the last has run, the first two were refused.
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _executed.Contains(CommandIds.MarkdownCopyRichText), "the last command"));
        Assert.Equal(["file.save", CommandIds.EditAddComment, CommandIds.ViewRaw, CommandIds.MarkdownCopyRichText], _executed);
    }

    [Fact]
    public async Task Render_complete_needs_view_ready_for_the_newest_open()
    {
        _page.AutoReady = false;
        await StartAsync("x");
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsRenderComplete);
            return Task.CompletedTask;
        });
        Task wait = _ui.RunAsync(() => Session.WaitForRenderCompleteAsync(TestContext.Current.CancellationToken));
        await _page.SendEventAsync(BridgeMessages.ViewReady, new ViewReadyPayload { DocId = Session.DocId, Surface = Surface.Editor, Seq = 1 });
        await wait.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await _page.ConnectAsync(); // a reload starts over
        await _page.WaitForAsync("doc.open", 2);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the reopen"));
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsRenderComplete);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Render_status_follows_the_page_for_the_tab()
    {
        _page.AutoReady = false;
        await StartAsync("x");
        await _ui.RunAsync(() =>
        {
            Assert.Equal(TabRenderState.Rendering, Tab.RenderState);
            Assert.Equal("Rendering…", Tab.RenderStatusDisplay);
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.ViewReady, new ViewReadyPayload { DocId = Session.DocId, Surface = Surface.Editor, Seq = 1 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.RenderState == TabRenderState.Complete, "render complete"));
        await _ui.RunAsync(() =>
        {
            Assert.Equal(string.Empty, Tab.RenderStatusDisplay);
            Session.Dispose();
            Assert.Equal(TabRenderState.None, Tab.RenderState);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task In_rendered_mode_the_render_status_waits_for_the_first_preview_but_not_for_later_versions()
    {
        // Merge of folio-7aq.14 and folio-7aq.16: the status bar counts the preview, but typing does not flash "Rendering…".
        await StartAsync("# T\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the open"));
        long version = 0;
        await _ui.RunAsync(() =>
        {
            version = Session.Version;
            Assert.Equal(TabRenderState.Rendering, Tab.RenderState); // view.ready came, the preview did not
            return Task.CompletedTask;
        });

        await _page.SendEventAsync(BridgeMessages.RenderCompleted, new RenderCompletedPayload { DocId = Session.DocId, Seq = 1, Version = version, DurationMs = 4, BlockErrors = 0 });
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Tab.RenderState == TabRenderState.Complete, "render status complete"));

        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 4, 1, 4, "x"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == version + 1, "the edit"));
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsRenderComplete); // waiters keep the strict rule
            Assert.Equal(TabRenderState.Complete, Tab.RenderState);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task In_rendered_mode_render_complete_also_needs_render_completed_for_the_newest_seq_and_version()
    {
        await StartAsync("# T\n", tab => tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Rendered);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the open"));
        long version = 0;
        await _ui.RunAsync(() =>
        {
            version = Session.Version;
            Assert.False(Session.IsRenderComplete); // view.ready came, the preview did not
            return Task.CompletedTask;
        });

        // A stale report (an older version) does not complete it, nor one for another document.
        await _page.SendEventAsync(BridgeMessages.RenderCompleted, new RenderCompletedPayload { DocId = Session.DocId, Seq = 1, Version = version - 1, DurationMs = 5, BlockErrors = 0 });
        await _page.SendEventAsync(BridgeMessages.RenderCompleted, new RenderCompletedPayload { DocId = "other", Seq = 1, Version = version, DurationMs = 5, BlockErrors = 0 });
        await _ui.RunAsync(async () =>
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.False(Session.IsRenderComplete);
        });

        Task wait = _ui.RunAsync(() => Session.WaitForRenderCompleteAsync(TestContext.Current.CancellationToken));
        await _page.SendEventAsync(BridgeMessages.RenderCompleted, new RenderCompletedPayload { DocId = Session.DocId, Seq = 1, Version = version, DurationMs = 12.5, BlockErrors = 0 });
        await wait.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // An edit makes the preview stale again until the page reports the new version.
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 4, 1, 4, "x"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == version + 1, "the edit"));
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsRenderComplete);
            return Task.CompletedTask;
        });
        wait = _ui.RunAsync(() => Session.WaitForRenderCompleteAsync(TestContext.Current.CancellationToken));
        await _page.SendEventAsync(BridgeMessages.RenderCompleted, new RenderCompletedPayload { DocId = Session.DocId, Seq = 1, Version = version + 1, DurationMs = 3, BlockErrors = 0 });
        await wait.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Raw mode needs no preview: switching to it completes a stale state.
        await _page.TypeAsync(ChangeOrigin.User, BridgeTestPage.Edit(1, 5, 1, 5, "y"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.Version == version + 2, "the second edit"));
        await _ui.RunAsync(() =>
        {
            Assert.False(Session.IsRenderComplete);
            Tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
            Assert.True(Session.IsRenderComplete);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Changing_line_endings_tells_the_page_the_model_eol_sends_no_text_and_still_saves_exactly()
    {
        await StartAsync("a\r\nb\r\nc");
        await _ui.RunAsync(async () => Assert.True(await Tab.ChangeLineEndingsAsync(LineEnding.Lf)));
        await _page.WaitForAsync("doc.setOptions");
        DocSetOptionsPayload options = _page.LastEvent(BridgeMessages.DocSetOptions)!;
        Assert.Equal(EolKind.Lf, options.Eol);
        Assert.Equal(0, _page.Count("doc.applyEdits")); // the page holds the same lines; only its model EOL moves
        Assert.Equal(1, _page.Count("doc.open"));

        await _ui.RunAsync(async () =>
        {
            Assert.True(Tab.IsDirty);
            Assert.True(await Tab.SaveAsync()); // the pre-save flush hash still matches (both sides hash LF text)
            Assert.False(Tab.IsDirty);
            return;
        });
        Assert.Equal("a\nb\nc", FileText());
        Assert.Equal(1, _page.Count("doc.flush"));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Reopening_with_another_encoding_replaces_the_page_text_and_the_file_still_saves_to_the_same_bytes()
    {
        await StartAsync("café\n");
        await _ui.RunAsync(async () => Assert.True(await Tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252)));
        await _page.WaitForAsync("doc.applyEdits");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _page.Text == "cafÃ©\n" && Session.Version == _page.Version, "the host echo"));
        Assert.Equal("cafÃ©\n", _page.Text);
        DocApplyEditsPayload applied = _page.Received.Where(e => e.Type == "doc.applyEdits").Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocApplyEditsPayload)!).Single();
        Assert.Equal(ApplyEditsReason.Revert, applied.Reason);

        await _ui.RunAsync(async () =>
        {
            Assert.Equal(DocumentEncoding.Windows1252, Tab.Document.Encoding);
            Assert.False(Tab.IsDirty);
            Assert.True(await Tab.SaveAsync()); // nothing to save: a re-decode is not an edit
        });
        Assert.Equal("café\n", FileText());
    }

    [Fact]
    public async Task An_automatic_reload_is_sent_as_one_reload_edit_with_highlight_and_keep_scroll_and_its_echo_is_not_applied_again()
    {
        await StartAsync("keep 1\r\nkeep 2\r\nold\r\nkeep 3\r\n");

        // The page holds the reload until the test lets it go: the interleaving of CI run 48999665410 (folio-efz), where the
        // host had sent doc.applyEdits but the page had not applied it yet, now happens on every run.
        var pageMayApply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _page.BeforeApplyEdits = _ => pageMayApply.Task;
        long before = 0;
        await _ui.RunAsync(() =>
        {
            before = Session.Version;
            // What the change monitor's state machine does after it read the new bytes: swap the snapshot.
            Tab.ReplaceForExternalReload(Tab.Document.ApplyEdits([new DocumentEdit(3, 1, 3, 4, "new from the agent")]));
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("doc.applyEdits");
        await _ui.RunAsync(() =>
        {
            // Core took the reload first; the page still shows the old line, and neither version moved (the host counts the
            // version from the page's echo). So "Session.Version == _page.Version" alone already holds here: it is no sign
            // that the echo arrived, which is why the wait below also needs the version to pass the one before the reload.
            Assert.Equal("keep 1\r\nkeep 2\r\nnew from the agent\r\nkeep 3\r\n", Tab.Document.Text);
            Assert.Equal(before, Session.Version);
            Assert.Equal(before, _page.Version);
            Assert.Equal("keep 1\nkeep 2\nold\nkeep 3\n", _page.Text);
            return Task.CompletedTask;
        });
        pageMayApply.SetResult();
        await WaitForHostEchoAsync(before);

        DocApplyEditsPayload applied = _page.Received.Where(e => e.Type == "doc.applyEdits").Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocApplyEditsPayload)!).Single();
        Assert.Equal(ApplyEditsReason.Reload, applied.Reason);
        Assert.True(applied.Highlight);
        Assert.True(applied.KeepScroll);
        Folio.Core.Bridge.Protocol.TextEdit edit = Assert.Single(applied.Edits);
        Assert.Equal(3, edit.Range.StartLine);
        Assert.Equal(3, edit.Range.EndLine);
        Assert.Equal("keep 1\nkeep 2\nnew from the agent\nkeep 3\n", _page.Text);
        await _ui.RunAsync(() =>
        {
            Assert.Equal("keep 1\r\nkeep 2\r\nnew from the agent\r\nkeep 3\r\n", Tab.Document.Text); // the echo text was not applied
            Assert.Equal(1, _page.Count("doc.open"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Other_host_edits_are_never_highlighted()
    {
        await StartAsync("one\ntwo\nthree\n");
        long before = 0;
        await _ui.RunAsync(() =>
        {
            before = Session.Version;
            Tab.ApplyEdits([new DocumentEdit(1, 1, 1, 4, "ONE")]); // a plain Core-side edit
            return Task.CompletedTask;
        });
        await _page.WaitForAsync("doc.applyEdits");
        await WaitForHostEchoAsync(before);
        DocApplyEditsPayload applied = _page.Received.Where(e => e.Type == "doc.applyEdits").Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocApplyEditsPayload)!).Single();
        Assert.Equal(ApplyEditsReason.Reload, applied.Reason);
        Assert.False(applied.Highlight);
        Assert.True(applied.KeepScroll);
    }

    [Fact]
    public async Task A_raw_tab_is_render_complete_without_any_render_completed()
    {
        await StartAsync("# T\n");
        await _ui.RunAsync(() => Session.WaitForRenderCompleteAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(0, _page.Count("render.completed"));
    }

    [Fact]
    public async Task Error_report_with_a_diverged_page_reloads_it_from_Core()
    {
        await StartAsync("core text\n");
        _page.ChangeSilently("page text\n");
        await _page.SendEventAsync(BridgeMessages.ErrorReport, new ErrorReportPayload { Message = "isEolChange", Source = ErrorSource.Error });
        await _page.WaitForAsync("doc.open", 2);
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _page.Opens == 2, "the page to load the reopen"));
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => _page.Opens == 2, "the page to load the reopen"));
        Assert.Equal("core text\n", _page.Text);
    }

    [Fact]
    public async Task Error_report_with_a_consistent_page_changes_nothing()
    {
        await StartAsync("same\n");
        await _page.SendEventAsync(BridgeMessages.ErrorReport, new ErrorReportPayload { Message = "unrelated", Source = ErrorSource.UnhandledRejection });
        await _page.WaitForAsync("doc.flush");
        await _ui.RunAsync(async () =>
        {
            // Let the check finish.
            await Task.Delay(100);
        });
        Assert.Equal(1, _page.Count("doc.open"));
    }

    [Fact]
    public async Task Dispose_detaches_the_save_check()
    {
        await StartAsync("x\n");
        await _ui.RunAsync(async () =>
        {
            Session.Dispose();
            Tab.ApplyEdits([DocumentEdit.Insert(1, 1, "y")]);
            Assert.True(await Tab.SaveAsync());
        });
        Assert.Equal(0, _page.Count("doc.flush"));
        Assert.Equal("yx\n", FileText());
    }
}
