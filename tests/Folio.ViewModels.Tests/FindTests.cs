using Folio.ViewModels.Commands;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Search;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests;

/// <summary>Find and Replace in the open document: the commands, which view they act on, read-only documents (folio-6ov, ADR 0824).</summary>
public sealed class FindTests
{
    private static FolioCommand Command(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command), $"{id} is not registered");
        return command!;
    }

    private static async Task<(WindowViewModel Window, DocumentTabViewModel Tab, List<string> Actions, List<FindRequest> Html)> OpenAsync(
        TestApp t, string name, string text = "alpha beta\n")
    {
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write(name, text), Ct);
        DocumentTabViewModel tab = window.ActiveTab!;
        var actions = new List<string>();
        var html = new List<FindRequest>();
        tab.EditorActionRequested += (_, e) => actions.Add(e.Action);
        tab.HtmlFindRequested += (_, e) => html.Add(e.Request);
        t.App.Commands.NotifyAllEnabledChanged();
        return (window, tab, actions, html);
    }

    // ---- the commands ----

    [Fact]
    public void The_find_commands_are_registered_in_the_search_category_with_their_keys()
    {
        using var t = new TestApp();
        (string Id, string Name, string Gesture)[] expected =
        [
            (CommandIds.SearchFind, "Find", "Ctrl+F"),
            (CommandIds.SearchFindNext, "Find Next", "F3"),
            (CommandIds.SearchFindPrevious, "Find Previous", "Shift+F3"),
            (CommandIds.SearchReplace, "Replace", "Ctrl+H"),
        ];
        foreach ((string id, string name, string gesture) in expected)
        {
            FolioCommand command = Command(t, id);
            Assert.Equal(name, command.DisplayName);
            Assert.Equal("Search", command.Category);
            Assert.Equal(gesture, command.DefaultGesture);
            Assert.False(command.IsEnabled); // no document open
        }
    }

    [Fact]
    public void The_editor_page_forwards_the_find_keys_to_the_host()
    {
        using var t = new TestApp();
        IReadOnlyList<Core.Bridge.Protocol.ForwardedShortcut> table = global::Folio.ViewModels.Editor.EditorShortcuts.FromCommands(t.App.Commands.Commands);
        Assert.Contains(table, s => s.Chord == "Ctrl+KeyF" && s.CommandId == CommandIds.SearchFind);
        Assert.Contains(table, s => s.Chord == "F3" && s.CommandId == CommandIds.SearchFindNext);
        Assert.Contains(table, s => s.Chord == "Shift+F3" && s.CommandId == CommandIds.SearchFindPrevious);
        Assert.Contains(table, s => s.Chord == "Ctrl+KeyH" && s.CommandId == CommandIds.SearchReplace);
    }

    [Fact]
    public async Task In_raw_view_every_find_command_asks_monaco()
    {
        using var t = new TestApp();
        (_, DocumentTabViewModel tab, List<string> actions, List<FindRequest> html) = await OpenAsync(t, "notes.txt");
        Assert.Equal(ViewMode.Raw, tab.ViewMode);
        Assert.True(Command(t, CommandIds.SearchFind).IsEnabled);
        Assert.True(Command(t, CommandIds.SearchReplace).IsEnabled);

        foreach (string id in (string[])[CommandIds.SearchFind, CommandIds.SearchFindNext, CommandIds.SearchFindPrevious, CommandIds.SearchReplace])
        {
            Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(id, null, Ct));
        }

        Assert.Equal(["find:editor", "findNext:editor", "findPrevious:editor", "replace:editor"], actions);
        Assert.Empty(html);
    }

    [Fact]
    public async Task In_split_view_the_key_origin_decides_and_without_one_the_page_decides()
    {
        using var t = new TestApp();
        (_, DocumentTabViewModel tab, List<string> actions, _) = await OpenAsync(t, "doc.md");
        tab.ViewMode = ViewMode.Split;

        await t.App.Commands.ExecuteAsync(CommandIds.SearchFind, new Dictionary<string, string> { ["from"] = "preview" }, Ct);
        await t.App.Commands.ExecuteAsync(CommandIds.SearchFindNext, new Dictionary<string, string> { ["from"] = "editor" }, Ct);
        await t.App.Commands.ExecuteAsync(CommandIds.SearchFindPrevious, null, Ct); // menu, palette: the page knows where the keyboard was
        await t.App.Commands.ExecuteAsync(CommandIds.SearchFind, "needle: x", Ct); // a query, colons and all
        await t.App.Commands.ExecuteAsync(CommandIds.SearchReplace, new Dictionary<string, string> { ["from"] = "preview" }, Ct);

        Assert.Equal(["find:preview", "findNext:editor", "findPrevious:", "find::needle: x", "replace:editor"], actions);
        Assert.Equal(ViewMode.Split, tab.ViewMode);
    }

    [Fact]
    public async Task In_rendered_view_find_acts_on_the_preview_and_replace_switches_to_split_to_edit_the_source()
    {
        using var t = new TestApp();
        (_, DocumentTabViewModel tab, List<string> actions, _) = await OpenAsync(t, "doc.md");
        Assert.Equal(ViewMode.Rendered, tab.ViewMode); // Markdown opens Rendered (ADR 0733)

        await t.App.Commands.ExecuteAsync(CommandIds.SearchFind, null, Ct);
        await t.App.Commands.ExecuteAsync(CommandIds.SearchFindNext, new Dictionary<string, string> { ["from"] = "editor" }, Ct);
        Assert.Equal(["find:preview", "findNext:preview"], actions);
        Assert.Equal(ViewMode.Rendered, tab.ViewMode);

        await t.App.Commands.ExecuteAsync(CommandIds.SearchReplace, null, Ct);
        Assert.Equal(ViewMode.Split, tab.ViewMode);
        Assert.Equal("replace:editor", actions[^1]);
    }

    [Fact]
    public async Task Replace_is_disabled_with_a_reason_for_a_read_only_document_and_find_still_works()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("ro.md", "alpha\n");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            WindowViewModel window = t.App.NewWindow();
            await window.OpenDocumentAsync(path, Ct);
            DocumentTabViewModel tab = window.ActiveTab!;
            await tab.RefreshFileAttributesAsync();
            t.App.Commands.NotifyAllEnabledChanged();
            var actions = new List<string>();
            tab.EditorActionRequested += (_, e) => actions.Add(e.Action);

            Assert.True(tab.IsReadOnly);
            Assert.False(tab.CanReplace);
            Assert.Equal(DocumentFind.ReadOnlyReplaceReason, tab.ReplaceUnavailableReason);
            Assert.False(Command(t, CommandIds.SearchReplace).IsEnabled);
            Assert.True(Command(t, CommandIds.SearchFind).IsEnabled);

            Assert.Null(tab.RunFind(FindAction.Replace));
            Assert.Empty(actions);
            Assert.Equal(ViewMode.Rendered, tab.ViewMode); // not switched to Split for an edit that cannot happen

            Assert.NotNull(tab.RunFind(FindAction.Find));
            Assert.Equal(["find:preview"], actions);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task An_html_tab_sends_its_rendered_view_requests_to_the_html_view_and_follows_the_keyboard_in_split()
    {
        using var t = new TestApp();
        (_, DocumentTabViewModel tab, List<string> actions, List<FindRequest> html) = await OpenAsync(t, "page.html", "<p>alpha</p>\n");
        Assert.Equal(ViewMode.Rendered, tab.ViewMode);

        tab.RunFind(FindAction.Find, FocusRegion.Preview);
        tab.RunFind(FindAction.FindNext);
        Assert.Equal([new FindRequest(FindAction.Find, FindPane.Preview), new FindRequest(FindAction.FindNext, FindPane.Preview)], html);
        Assert.Empty(actions);

        tab.ViewMode = ViewMode.Split;
        tab.NoteKeyboardPane(FindPane.Editor);
        tab.RunFind(FindAction.Find);
        Assert.Equal(["find:editor"], actions);

        tab.NoteKeyboardPane(FindPane.Preview);
        tab.RunFind(FindAction.FindPrevious);
        Assert.Equal(new FindRequest(FindAction.FindPrevious, FindPane.Preview), html[^1]);

        // A key pressed in the HTML view names it; Replace always edits the source.
        tab.NoteKeyboardPane(FindPane.Editor);
        tab.RunFind(FindAction.FindNext, FocusRegion.Preview);
        Assert.Equal(FindPane.Preview, tab.LastKeyboardPane);
        tab.RunFind(FindAction.Replace, FocusRegion.Preview);
        Assert.Equal("replace:editor", actions[^1]);
    }

    // ---- the pure rules ----

    [Theory]
    [InlineData(FindAction.Find, ViewMode.Raw, false, null, null, FindPane.Editor)]
    [InlineData(FindAction.Find, ViewMode.Rendered, false, FindPane.Editor, null, FindPane.Preview)]
    [InlineData(FindAction.Replace, ViewMode.Rendered, false, null, null, FindPane.Editor)]
    [InlineData(FindAction.Replace, ViewMode.Split, true, FindPane.Preview, FindPane.Preview, FindPane.Editor)]
    [InlineData(FindAction.FindNext, ViewMode.Split, false, FindPane.Preview, FindPane.Editor, FindPane.Preview)]
    [InlineData(FindAction.FindNext, ViewMode.Split, false, null, FindPane.Preview, null)]
    [InlineData(FindAction.FindNext, ViewMode.Split, true, null, FindPane.Preview, FindPane.Preview)]
    [InlineData(FindAction.FindNext, ViewMode.Split, true, null, null, FindPane.Editor)]
    public void Resolve_picks_the_view(FindAction action, ViewMode mode, bool html, FindPane? named, FindPane? last, FindPane? expected) =>
        Assert.Equal(expected, DocumentFind.Resolve(action, mode, html, named, last));

    [Fact]
    public void Read_argument_understands_every_origin()
    {
        Assert.Equal((null, null), DocumentFind.ReadArgument(null));
        Assert.Equal((null, "q"), DocumentFind.ReadArgument("q"));
        Assert.Equal((FindPane.Preview, null), DocumentFind.ReadArgument(FocusRegion.Preview));
        Assert.Equal((FindPane.Editor, null), DocumentFind.ReadArgument(FocusRegion.Editor));
        Assert.Equal((null, null), DocumentFind.ReadArgument(FocusRegion.TabStrip));
        Assert.Equal((FindPane.Editor, null), DocumentFind.ReadArgument(new Dictionary<string, string> { ["from"] = "editor" }));
        Assert.Equal((FindPane.Preview, null), DocumentFind.ReadArgument(new Dictionary<string, string> { ["from"] = "preview" }));
        Assert.Equal((null, null), DocumentFind.ReadArgument(new Dictionary<string, string> { ["from"] = "outline" }));
        Assert.Equal((null, null), DocumentFind.ReadArgument(new Dictionary<string, string> { ["from"] = "page" }));
        Assert.Equal((null, null), DocumentFind.ReadArgument(42));
    }

    [Fact]
    public void Editor_actions_name_the_verb_the_pane_and_the_query()
    {
        Assert.Equal("find:", DocumentFind.ToEditorAction(new FindRequest(FindAction.Find, null)));
        Assert.Equal("findNext:preview", DocumentFind.ToEditorAction(new FindRequest(FindAction.FindNext, FindPane.Preview)));
        Assert.Equal("findPrevious:editor", DocumentFind.ToEditorAction(new FindRequest(FindAction.FindPrevious, FindPane.Editor)));
        Assert.Equal("replace:editor:a:b", DocumentFind.ToEditorAction(new FindRequest(FindAction.Replace, FindPane.Editor, "a:b")));
        Assert.Equal("find::", DocumentFind.ToEditorAction(new FindRequest(FindAction.Find, null, string.Empty)));
    }

    // ---- the HTML view's find bar ----

    [Fact]
    public void The_html_find_bar_opens_searches_moves_and_closes()
    {
        var find = new HtmlFindViewModel();
        var sent = new List<HtmlFindCommand>();
        find.CommandRequested += (_, c) => sent.Add(c);

        find.Handle(new FindRequest(FindAction.FindNext, FindPane.Preview)); // nothing to search for yet: opens
        Assert.True(find.IsOpen);
        Assert.Equal([HtmlFindOperation.FocusInput], sent.Select(c => c.Operation));
        Assert.Equal(string.Empty, find.StatusText);

        sent.Clear();
        find.Query = "alpha";
        Assert.Equal(new HtmlFindCommand(HtmlFindOperation.Start, "alpha", false, false), sent.Single());
        find.ReportMatches(12, -1);
        Assert.Equal("12 found", find.StatusText);
        find.ReportMatches(12, 3);
        Assert.Equal("3 of 12", find.StatusText);

        sent.Clear();
        find.MatchCase = true;
        find.WholeWord = true;
        find.Handle(new FindRequest(FindAction.FindNext, FindPane.Preview));
        find.Handle(new FindRequest(FindAction.FindPrevious, FindPane.Preview));
        Assert.Equal(
            [new HtmlFindCommand(HtmlFindOperation.Start, "alpha", true, false), new HtmlFindCommand(HtmlFindOperation.Start, "alpha", true, true),
             new HtmlFindCommand(HtmlFindOperation.Next, "alpha", true, true), new HtmlFindCommand(HtmlFindOperation.Previous, "alpha", true, true)],
            sent);

        find.ReportMatches(0, -1);
        Assert.Equal("No results", find.StatusText);

        sent.Clear();
        find.Close();
        Assert.False(find.IsOpen);
        Assert.Equal([HtmlFindOperation.Stop], sent.Select(c => c.Operation));
        Assert.Equal("alpha", find.Query); // kept for the next Find

        sent.Clear();
        find.OnDocumentReloaded(); // closed: nothing to do
        Assert.Empty(sent);
        find.Handle(new FindRequest(FindAction.FindNext, FindPane.Preview)); // reopens with the same query and searches
        Assert.Equal([HtmlFindOperation.Start, HtmlFindOperation.FocusInput], sent.Select(c => c.Operation));

        sent.Clear();
        find.OnDocumentReloaded(); // the page loaded again: count again
        Assert.Equal([HtmlFindOperation.Start], sent.Select(c => c.Operation));

        sent.Clear();
        find.Query = string.Empty;
        Assert.Equal([HtmlFindOperation.Stop], sent.Select(c => c.Operation));
        Assert.Equal(string.Empty, find.StatusText);
    }

    [Fact]
    public void The_html_find_bar_takes_a_query_and_says_when_the_runtime_cannot_find()
    {
        var find = new HtmlFindViewModel();
        var sent = new List<HtmlFindCommand>();
        find.CommandRequested += (_, c) => sent.Add(c);
        find.Open("needle");
        Assert.Equal([HtmlFindOperation.Start, HtmlFindOperation.FocusInput], sent.Select(c => c.Operation));
        Assert.Equal("needle", sent[0].Query);

        find.ReportUnavailable();
        Assert.Equal(HtmlFindViewModel.UnavailableText, find.StatusText);
    }

    [Theory]
    [InlineData("", 5, 2, "")]
    [InlineData("x", 0, 0, "No results")]
    [InlineData("x", 4, 0, "4 found")]
    [InlineData("x", 4, 3, "3 of 4")]
    public void Status_text_formats(string query, int count, int active, string expected) =>
        Assert.Equal(expected, HtmlFindViewModel.FormatStatus(query, count, active));
}
