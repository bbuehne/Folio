using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Edit > Undo, Redo, Cut, Copy, Paste and Select All (folio-tdo, ADR 0851): a focused shell text box takes them, otherwise the
/// active tab sends them to the view the keyboard is in; their enablement follows the page's edit state, the read-only state and the
/// view; their shortcuts are shown, never bound. The bridge itself is covered by <c>BridgeSessionEditTests</c>.
/// </summary>
public sealed class EditCommandTests
{
    private static readonly string[] Ids = [CommandIds.EditUndo, CommandIds.EditRedo, CommandIds.EditCut, CommandIds.EditCopy, CommandIds.EditPaste, CommandIds.EditSelectAll];

    private static EditorEditState State(EditPane pane = EditPane.Editor, bool canUndo = false, bool canRedo = false, bool readOnly = false, bool hasSelection = false) =>
        new() { Pane = pane, CanUndo = canUndo, CanRedo = canRedo, ReadOnly = readOnly, HasSelection = hasSelection };

    private static bool Enabled(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command));
        return command!.IsEnabled;
    }

    private static async Task<(TestApp App, DocumentTabViewModel Tab, FakePage Page)> OpenAsync(string name = "doc.md", string text = "a\n")
    {
        var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write(name, text), Ct);
        DocumentTabViewModel tab = window.ActiveTab!;
        var page = new FakePage();
        tab.PageLink = page;
        return (t, tab, page);
    }

    [Fact]
    public void The_six_commands_show_their_usual_keys_but_bind_none()
    {
        using var t = new TestApp();
        string[] keys = ["Ctrl+Z", "Ctrl+Y", "Ctrl+X", "Ctrl+C", "Ctrl+V", "Ctrl+A"];
        string[] names = ["Undo", "Redo", "Cut", "Copy", "Paste", "Select All"];
        for (int i = 0; i < Ids.Length; i++)
        {
            FolioCommand command = t.App.Commands.Commands.Single(c => c.Id == Ids[i]);
            Assert.Equal(names[i], command.DisplayName);
            Assert.Equal("Edit", command.Category);
            Assert.Null(command.DefaultGesture); // a bound key would take Ctrl+C from the editor and every text box
            Assert.Equal(keys[i], command.ScopedGesture);
            Assert.Equal(FolioCommand.EditingScope, command.GestureScope);
        }

        // Nothing else may claim those keys as a window binding (it would be forwarded from the page and run twice).
        Assert.DoesNotContain(t.App.Commands.Commands, c => c.DefaultGesture is "Ctrl+Z" or "Ctrl+Y" or "Ctrl+X" or "Ctrl+C" or "Ctrl+V" or "Ctrl+A");
    }

    [Fact]
    public void Without_a_tab_or_a_page_report_they_are_off()
    {
        using var t = new TestApp();
        Assert.All(Ids, id => Assert.False(Enabled(t, id), id));
    }

    [Fact]
    public async Task In_the_editor_they_follow_the_page_state_and_the_read_only_state()
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync();
        using TestApp app = t;
        Assert.All(Ids, id => Assert.False(Enabled(t, id), id)); // no report from the page yet

        tab.NotePageEditState(State());
        Assert.False(Enabled(t, CommandIds.EditUndo));
        Assert.False(Enabled(t, CommandIds.EditRedo));
        Assert.True(Enabled(t, CommandIds.EditCut));
        Assert.True(Enabled(t, CommandIds.EditCopy)); // no selection copies the line, as Monaco
        Assert.True(Enabled(t, CommandIds.EditPaste));
        Assert.True(Enabled(t, CommandIds.EditSelectAll));

        tab.NotePageEditState(State(canUndo: true, canRedo: true));
        Assert.True(Enabled(t, CommandIds.EditUndo));
        Assert.True(Enabled(t, CommandIds.EditRedo));

        tab.NotePageEditState(State(canUndo: true, canRedo: true, readOnly: true));
        Assert.False(Enabled(t, CommandIds.EditUndo));
        Assert.False(Enabled(t, CommandIds.EditRedo));
        Assert.False(Enabled(t, CommandIds.EditCut));
        Assert.False(Enabled(t, CommandIds.EditPaste));
        Assert.True(Enabled(t, CommandIds.EditCopy));
        Assert.True(Enabled(t, CommandIds.EditSelectAll));
    }

    [Fact]
    public async Task A_read_only_tab_has_no_cut_or_paste_even_before_the_page_says_so()
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync();
        using TestApp app = t;
        // Through the reader: opening the tab reads the attribute in the background, and only the newest read counts.
        tab.AttributeReader = static _ => FileProtection.ReadOnly;
        await tab.RefreshFileAttributesAsync();
        tab.NotePageEditState(State(canUndo: true));
        Assert.False(Enabled(t, CommandIds.EditCut));
        Assert.False(Enabled(t, CommandIds.EditPaste));
        Assert.False(Enabled(t, CommandIds.EditUndo));
        Assert.True(Enabled(t, CommandIds.EditCopy));
    }

    [Fact]
    public async Task In_the_rendered_view_only_copy_with_a_selection_and_select_all()
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync();
        using TestApp app = t;
        tab.NotePageEditState(State(EditPane.Preview, canUndo: true, canRedo: true));
        Assert.False(Enabled(t, CommandIds.EditUndo));
        Assert.False(Enabled(t, CommandIds.EditRedo));
        Assert.False(Enabled(t, CommandIds.EditCut));
        Assert.False(Enabled(t, CommandIds.EditPaste));
        Assert.False(Enabled(t, CommandIds.EditCopy));
        Assert.True(Enabled(t, CommandIds.EditSelectAll));
        tab.NotePageEditState(State(EditPane.Preview, hasSelection: true));
        Assert.True(Enabled(t, CommandIds.EditCopy));
    }

    [Fact]
    public async Task A_new_page_state_raises_CanExecuteChanged_on_the_edit_commands()
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync();
        using TestApp app = t;
        Assert.True(t.App.Commands.TryGet(CommandIds.EditUndo, out FolioCommand? undo));
        int raised = 0;
        ((System.Windows.Input.ICommand)undo!).CanExecuteChanged += (_, _) => raised++;
        tab.NotePageEditState(State(canUndo: true));
        Assert.True(raised > 0);
        int before = raised;
        tab.NotePageEditState(State(canUndo: true)); // the same state: nothing
        Assert.Equal(before, raised);
    }

    [Fact]
    public async Task The_commands_go_to_the_page_of_the_active_tab()
    {
        (TestApp t, DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        using TestApp app = t;
        tab.NotePageEditState(State(canUndo: true, canRedo: true));
        foreach (string id in Ids)
        {
            Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, null, Ct));
        }

        Assert.Equal([EditCommand.Undo, EditCommand.Redo, EditCommand.Cut, EditCommand.Copy, EditCommand.Paste, EditCommand.SelectAll], page.Edits);
    }

    [Fact]
    public async Task A_focused_text_box_takes_them_instead_of_the_document()
    {
        (TestApp t, DocumentTabViewModel tab, FakePage page) = await OpenAsync();
        using TestApp app = t;
        tab.NotePageEditState(State(canUndo: true));
        var box = new FakeTextInput { Focused = true, Allowed = { EditCommand.Paste, EditCommand.SelectAll } };
        t.App.TextInputEditing = box;

        Assert.False(Enabled(t, CommandIds.EditUndo)); // the box has nothing to undo, whatever the document has
        Assert.True(Enabled(t, CommandIds.EditPaste));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.EditPaste, null, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.EditSelectAll, null, Ct));
        Assert.Equal([EditCommand.Paste, EditCommand.SelectAll], box.Ran);
        Assert.Empty(page.Edits);

        box.Focused = false; // the keyboard went back to the document
        Assert.True(Enabled(t, CommandIds.EditUndo));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.EditUndo, null, Ct));
        Assert.Equal([EditCommand.Undo], page.Edits);
    }

    [Theory]
    [InlineData(ViewMode.Rendered, null, EditView.HtmlView)]
    [InlineData(ViewMode.Raw, null, EditView.Page)]
    [InlineData(ViewMode.Split, null, EditView.Page)]
    [InlineData(ViewMode.Split, Search.FindPane.Preview, EditView.HtmlView)]
    [InlineData(ViewMode.Split, Search.FindPane.Editor, EditView.Page)]
    public async Task An_html_tab_uses_its_isolated_view_where_find_would(ViewMode mode, Search.FindPane? last, EditView expected)
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync("page.html", "<p>x</p>\n");
        using TestApp app = t;
        tab.ViewMode = mode;
        if (last is { } pane) tab.NoteKeyboardPane(pane);
        Assert.Equal(expected, tab.EditView);
    }

    [Fact]
    public async Task The_html_view_offers_copy_and_select_all_only_and_the_pdf_view_nothing()
    {
        (TestApp t, DocumentTabViewModel tab, _) = await OpenAsync("page.html", "<p>x</p>\n");
        using TestApp app = t;
        tab.ViewMode = ViewMode.Rendered;
        Assert.False(tab.CanRunEdit(EditCommand.Copy)); // no isolated view attached yet

        (TestApp t2, DocumentTabViewModel tex, _) = await OpenAsync("paper.tex", "\\documentclass{article}\n");
        using TestApp app2 = t2;
        tex.ViewMode = ViewMode.Rendered;
        Assert.Equal(EditView.PdfView, tex.EditView);
        Assert.All(Enum.GetValues<EditCommand>(), c => Assert.False(tex.CanRunEdit(c), c.ToString()));
    }

    private sealed class FakeTextInput : ITextInputEditing
    {
        public bool Focused { get; set; }

        public HashSet<EditCommand> Allowed { get; } = [];

        public List<EditCommand> Ran { get; } = [];

        public bool HasFocusedTextInput => Focused;

        public bool CanExecute(EditCommand command) => Focused && Allowed.Contains(command);

        public void Execute(EditCommand command) => Ran.Add(command);
    }

    private sealed class FakePage : IEditorPageLink
    {
        public List<EditCommand> Edits { get; } = [];

        public Task RunEditAsync(EditCommand command, CancellationToken cancellationToken)
        {
            Edits.Add(command);
            return Task.CompletedTask;
        }

        public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
