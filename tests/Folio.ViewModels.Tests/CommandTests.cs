using System.Reflection;
using System.Windows.Input;
using Folio.Core.Documents;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;

namespace Folio.ViewModels.Tests;

public sealed class CommandTests
{
    private static readonly string[] NeedsActiveTab =
    [
        CommandIds.FileSave, CommandIds.FileSaveAs, CommandIds.FileClose, CommandIds.ViewRaw, CommandIds.ViewRendered,
        CommandIds.ViewSplit, CommandIds.ViewCycle, CommandIds.FileRevert, CommandIds.FileCopyPath,
    ];

    private static bool Enabled(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command), $"{id} is not registered");
        return command!.IsEnabled;
    }

    // ---- registry shape ----

    [Fact]
    public void Every_command_id_constant_is_registered_exactly_once_with_a_valid_gesture()
    {
        using var t = new TestApp();
        string[] ids = [.. typeof(CommandIds)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (string)f.GetRawConstantValue()!)];

        Assert.Equal(ids.Order(), t.App.Commands.Commands.Select(c => c.Id).Order());
        Assert.All(t.App.Commands.Commands, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(c.Category));
            Assert.True(c.DefaultGesture is null || Gesture.IsValid(c.DefaultGesture), c.Id);
        });
    }

    [Fact]
    public void Default_gestures_do_not_collide()
    {
        using var t = new TestApp();
        string[] gestures = [.. t.App.Commands.Commands.Where(c => c.DefaultGesture is not null).Select(c => c.DefaultGesture!)];
        Assert.Equal(gestures.Length, gestures.Distinct(StringComparer.Ordinal).Count());
        // Ctrl+Shift+P was reserved for the palette (ADR 0064); folio-72m.15 registers it (ADR 0165).
        Assert.True(t.App.Commands.TryGet(CommandIds.AppCommandPalette, out FolioCommand? palette));
        Assert.Equal("Ctrl+Shift+P", palette!.DefaultGesture);
    }

    [Fact]
    public async Task Alt_F4_is_left_to_the_system_so_it_closes_only_the_current_window_and_Exit_has_no_gesture()
    {
        using var t = new TestApp();
        // ADR 0064 amendment: no command binds Alt+F4; Windows turns it into a close of the focused window.
        Assert.DoesNotContain(t.App.Commands.Commands, c => c.DefaultGesture == "Alt+F4");
        Assert.Null(t.App.Commands.Commands.Single(c => c.Id == CommandIds.FileExit).DefaultGesture);

        // What that close does (MainWindow.OnClosing -> WindowViewModel.CloseAsync): only this window goes.
        WindowViewModel first = t.App.NewWindow();
        WindowViewModel second = t.App.NewWindow();
        Assert.True(await second.CloseAsync(Ct));
        Assert.True(second.IsClosed);
        Assert.False(first.IsClosed);
        Assert.Single(t.App.Windows);
    }

    [Fact]
    public void Registering_a_duplicate_id_throws_and_commands_are_listed_by_category_then_name()
    {
        var registry = new CommandRegistry();
        static Task Noop(object? a, CancellationToken c) => Task.CompletedTask;
        registry.Register(new FolioCommand("b.two", "Zed", "B", null, Noop));
        registry.Register(new FolioCommand("a.one", "Beta", "A", null, Noop));
        registry.Register(new FolioCommand("a.two", "Alpha", "A", "Ctrl+Q", Noop));

        Assert.Throws<ArgumentException>(() => registry.Register(new FolioCommand("a.one", "Again", "A", null, Noop)));
        Assert.Equal(["a.two", "a.one", "b.two"], registry.Commands.Select(c => c.Id));
    }

    [Theory]
    [InlineData("Ctrl+S", true)]
    [InlineData("Ctrl+Shift+S", true)]
    [InlineData("Ctrl+Alt+Shift+F12", true)]
    [InlineData("Alt+F4", true)]
    [InlineData("Ctrl+Tab", true)]
    [InlineData("A", true)]
    [InlineData("", false)]
    [InlineData("Shift+Ctrl+S", false)]
    [InlineData("Ctrl+Ctrl+S", false)]
    [InlineData("Ctrl+s", false)]
    [InlineData("Ctrl+", false)]
    [InlineData("Ctrl+F25", false)]
    [InlineData("Control+S", false)]
    [InlineData("Ctrl+Foo", false)]
    public void Gesture_format(string gesture, bool valid)
    {
        Assert.Equal(valid, Gesture.IsValid(gesture));
        if (!valid)
        {
            Assert.Throws<ArgumentException>(() => Gesture.Validate(gesture));
        }
    }

    // ---- enablement ----

    [Fact]
    public void With_no_window_only_the_window_independent_commands_are_enabled()
    {
        using var t = new TestApp();

        foreach (string id in NeedsActiveTab.Concat([CommandIds.FileSaveAll, CommandIds.FileCloseWindow, CommandIds.TabNext,
                     CommandIds.TabPrevious, CommandIds.TabMoveToNewWindow, CommandIds.WindowMergeAll]))
        {
            Assert.False(Enabled(t, id), id);
        }

        foreach (string id in new[] { CommandIds.FileNew, CommandIds.FileOpen, CommandIds.FileOpenRecent, CommandIds.FileNewWindow, CommandIds.FileExit })
        {
            Assert.True(Enabled(t, id), id);
        }
    }

    [Fact]
    public async Task Executing_a_disabled_or_unknown_command_reports_it_and_does_nothing()
    {
        using var t = new TestApp();

        Assert.Equal(CommandExecutionResult.Disabled, await t.App.Commands.ExecuteAsync(CommandIds.FileSave, null, Ct));
        Assert.Equal(CommandExecutionResult.UnknownCommand, await t.App.Commands.ExecuteAsync("nope.nothing", null, Ct));
        Assert.Empty(t.App.Windows);

        FolioCommand save = t.App.Commands.Commands.Single(c => c.Id == CommandIds.FileSave);
        await Assert.ThrowsAsync<InvalidOperationException>(() => save.ExecuteAsync(null, Ct));
    }

    [Fact]
    public async Task New_file_creates_a_window_when_none_exists_and_enables_the_tab_commands()
    {
        using var t = new TestApp();

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.FileNew, null, Ct));

        DocumentTabViewModel tab = Assert.Single(Assert.Single(t.App.Windows).Tabs);
        Assert.True(tab.IsUntitled);
        Assert.True(Enabled(t, CommandIds.FileSave));
        Assert.True(Enabled(t, CommandIds.FileSaveAs));
        Assert.True(Enabled(t, CommandIds.FileClose));
        Assert.True(Enabled(t, CommandIds.FileCloseWindow));
        Assert.False(Enabled(t, CommandIds.FileRevert)); // untitled: nothing to reload
        Assert.False(Enabled(t, CommandIds.FileCopyPath));
        Assert.False(Enabled(t, CommandIds.FileSaveAll)); // nothing dirty
        Assert.False(Enabled(t, CommandIds.TabNext)); // one tab
        Assert.False(Enabled(t, CommandIds.TabMoveToNewWindow));
        Assert.False(Enabled(t, CommandIds.WindowMergeAll)); // one window
    }

    [Fact]
    public void Save_all_follows_dirty_state_and_listeners_are_notified()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();
        FolioCommand saveAll = t.App.Commands.Commands.Single(c => c.Id == CommandIds.FileSaveAll);
        var notified = new List<string?>();
        saveAll.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        int canExecuteChanged = 0;
        ((ICommand)saveAll).CanExecuteChanged += (_, _) => canExecuteChanged++;
        Assert.False(((ICommand)saveAll).CanExecute(null));

        tab.ApplyEdits([TextEdit.Insert(1, 1, "x")]);

        Assert.True(saveAll.IsEnabled);
        Assert.True(((ICommand)saveAll).CanExecute(null));
        Assert.Contains(nameof(FolioCommand.IsEnabled), notified);
        Assert.True(canExecuteChanged > 0);
    }

    // ---- ICommand.Execute is async void: failures must be caught, raised and shown (folio-72m.19) ----

    [Fact]
    public async Task Command_started_through_ICommand_that_throws_after_yielding_is_raised_on_Failed_not_thrown()
    {
        var failure = new InvalidOperationException("boom");
        var command = new FolioCommand("x.fail", "Fail", "Test", null, async (_, _) =>
        {
            await Task.Yield();
            throw failure;
        });
        var raised = new TaskCompletionSource<CommandFailedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        command.Failed += (_, e) => raised.TrySetResult(e);

        ((ICommand)command).Execute(null); // returns immediately; the exception must not escape the async void

        CommandFailedEventArgs args = await raised.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Same(command, args.Command);
        Assert.Same(failure, args.Exception);
    }

    [Fact]
    public async Task Failure_from_a_menu_style_execute_is_shown_through_the_error_dialog()
    {
        using var t = new TestApp();
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FolioCommand openRecent = t.App.Commands.Commands.Single(c => c.Id == CommandIds.FileOpenRecent);
        openRecent.Failed += (_, _) => shown.TrySetResult();

        ((ICommand)openRecent).Execute(null); // needs a path argument, so it throws

        await shown.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        (string title, string message) = Assert.Single(t.Dialogs.Errors);
        Assert.Contains("Open Recent File", title, StringComparison.Ordinal);
        Assert.Contains("path", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cancellation_from_ICommand_is_not_reported()
    {
        using var t = new TestApp();
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registry = new CommandRegistry { FailureReporter = (c, ex) => t.Dialogs.ShowErrorAsync(c.Id, ex.Message) };
        var command = new FolioCommand("x.cancel", "Cancel", "Test", null, async (_, _) =>
        {
            await Task.Yield();
            ran.SetResult();
            throw new OperationCanceledException();
        });
        registry.Register(command);
        bool failed = false;
        command.Failed += (_, _) => failed = true;

        ((ICommand)command).Execute(null);
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await Task.Yield(); // let the continuation after the throw run

        Assert.False(failed);
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_failing_error_reporter_does_not_escape_the_async_void()
    {
        var command = new FolioCommand("x.fail", "Fail", "Test", null, (_, _) => throw new InvalidOperationException("boom"))
        {
            FailureReporter = (_, _) => throw new InvalidOperationException("dialog broke"),
        };
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        command.Failed += (_, _) => raised.TrySetResult();

        ((ICommand)command).Execute(null);

        await raised.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        // Reaching here without the test host crashing is the point: the reporter's exception was swallowed (and traced).
        await Task.Yield();
    }

    [Fact]
    public void Disabled_command_through_ICommand_does_nothing()
    {
        bool ran = false;
        var command = new FolioCommand("x.off", "Off", "Test", null, (_, _) =>
        {
            ran = true;
            return Task.CompletedTask;
        }, () => false);

        ((ICommand)command).Execute(null);

        Assert.False(ran);
    }

    [Fact]
    public void Typing_does_not_flood_enablement_notifications()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();
        tab.ApplyEdits([TextEdit.Insert(1, 1, "x")]); // first edit flips IsDirty
        FolioCommand save = t.App.Commands.Commands.Single(c => c.Id == CommandIds.FileSave);
        int count = 0;
        ((ICommand)save).CanExecuteChanged += (_, _) => count++;

        for (int i = 0; i < 20; i++)
        {
            tab.ApplyEdits([TextEdit.Insert(1, 1, "y")]);
        }

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task View_commands_depend_on_the_format_of_the_active_tab()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await OpenAsync(window, t.Temp.Write("a.md", "# a\n"));
        Assert.True(Enabled(t, CommandIds.ViewRendered));
        Assert.True(Enabled(t, CommandIds.ViewSplit));
        Assert.True(Enabled(t, CommandIds.ViewCycle));

        await OpenAsync(window, t.Temp.Write("b.txt", "b\n"));
        Assert.True(Enabled(t, CommandIds.ViewRaw));
        Assert.False(Enabled(t, CommandIds.ViewRendered));
        Assert.False(Enabled(t, CommandIds.ViewSplit));
        Assert.False(Enabled(t, CommandIds.ViewCycle));
        Assert.Equal(CommandExecutionResult.Disabled, await t.App.Commands.ExecuteAsync(CommandIds.ViewRendered, null, Ct));
    }

    [Fact]
    public async Task A_tex_file_offers_raw_rendered_and_split_views()
    {
        // ADR 0201 and 0203 (folio-7kw.4): LaTeX is back; its rendered view is the compiled PDF. (ADR 0200 had made .tex text-only.)
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(window, t.Temp.Write("paper.tex", "\\section{A}\n"));

        Assert.Equal("latex", tab.Format.LanguageId);
        Assert.True(tab.Format.HasIsolatedRenderedView);
        Assert.Equal([ViewMode.Raw, ViewMode.Rendered, ViewMode.Split], tab.AvailableViewModes);
        Assert.True(Enabled(t, CommandIds.ViewRaw));
        Assert.True(Enabled(t, CommandIds.ViewRendered));
        Assert.True(Enabled(t, CommandIds.ViewSplit));
        Assert.True(Enabled(t, CommandIds.ViewCycle));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewSplit, null, Ct));
        Assert.Equal(ViewMode.Split, tab.ViewMode);
    }

    [Fact]
    public async Task Read_only_documents_have_save_commands_disabled_but_can_be_closed()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("bad.txt", [.. "caf"u8, 0xC3, 0xA9, 0x20, 0xFF, 0x20, .. "ok"u8]);
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(window, path);
        Assert.True(tab.IsReadOnly);

        Assert.False(Enabled(t, CommandIds.FileSave));
        Assert.False(Enabled(t, CommandIds.FileSaveAs));
        Assert.False(Enabled(t, CommandIds.FileSaveAll));
        Assert.True(Enabled(t, CommandIds.FileClose));
        Assert.True(Enabled(t, CommandIds.FileRevert)); // reloading is harmless
        Assert.True(Enabled(t, CommandIds.FileCopyPath));
    }

    [Fact]
    public async Task Tab_and_window_commands_follow_counts()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        w1.NewDocument();
        w1.NewDocument();
        Assert.True(Enabled(t, CommandIds.TabNext));
        Assert.True(Enabled(t, CommandIds.TabPrevious));
        Assert.True(Enabled(t, CommandIds.TabMoveToNewWindow));
        Assert.False(Enabled(t, CommandIds.WindowMergeAll));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.TabMoveToNewWindow, null, Ct));
        Assert.Equal(2, t.App.Windows.Count);
        Assert.True(Enabled(t, CommandIds.WindowMergeAll));
        Assert.False(Enabled(t, CommandIds.TabMoveToNewWindow)); // new most-recent window has one tab

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.WindowMergeAll, null, Ct));
        Assert.Single(t.App.Windows);
        Assert.Equal(2, t.App.Windows[0].Tabs.Count);
    }

    [Fact]
    public async Task Move_tab_left_and_right_reorder_the_active_tab_and_stop_at_the_ends()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel a = window.NewDocument();
        DocumentTabViewModel b = window.NewDocument();
        DocumentTabViewModel c = window.NewDocument();
        window.ActiveTab = a;
        Assert.False(Enabled(t, CommandIds.TabMoveLeft)); // already first
        Assert.True(Enabled(t, CommandIds.TabMoveRight));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.TabMoveRight, null, Ct));
        Assert.Equal([b, a, c], window.Tabs);
        Assert.Same(a, window.ActiveTab);

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.TabMoveRight, null, Ct));
        Assert.Equal([b, c, a], window.Tabs);
        Assert.False(Enabled(t, CommandIds.TabMoveRight)); // now last
        Assert.Equal(CommandExecutionResult.Disabled, await t.App.Commands.ExecuteAsync(CommandIds.TabMoveRight, null, Ct));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.TabMoveLeft, null, Ct));
        Assert.Equal([b, a, c], window.Tabs);
        Assert.True(Enabled(t, CommandIds.TabMoveLeft));
    }

    [Fact]
    public void Pending_reveal_line_accepts_positive_lines_and_null_only()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();
        Assert.Null(tab.PendingRevealLine);

        tab.PendingRevealLine = 42;
        Assert.Equal(42, tab.PendingRevealLine);
        Assert.Throws<ArgumentOutOfRangeException>(() => tab.PendingRevealLine = 0);
        Assert.Equal(42, tab.PendingRevealLine);
        tab.PendingRevealLine = null;
        Assert.Null(tab.PendingRevealLine);
    }

    [Fact]
    public void A_range_reveal_needs_an_end_at_or_after_its_start_and_setting_the_line_clears_the_end()
    {
        using var t = new TestApp();
        DocumentTabViewModel tab = t.App.NewWindow().NewDocument();

        tab.RequestReveal(3, 7, 3, 13);
        Assert.Equal((3, 7, (3, 13)), (tab.PendingRevealLine, tab.PendingRevealColumn, tab.PendingRevealEnd));
        tab.RequestReveal(3, 7, 3, 7); // an empty range (a zero-length match) is allowed
        Assert.Equal((3, 7), tab.PendingRevealEnd);
        Assert.Throws<ArgumentOutOfRangeException>(() => tab.RequestReveal(3, 7, 2, 20)); // end line before the start
        Assert.Throws<ArgumentOutOfRangeException>(() => tab.RequestReveal(3, 7, 3, 6)); // end column before the start
        Assert.Throws<ArgumentOutOfRangeException>(() => tab.RequestReveal(3, 7, 4, 0));
        Assert.Equal((3, 7), tab.PendingRevealEnd); // a refused request changes nothing

        tab.PendingRevealLine = 9; // --line: caret only
        Assert.Null(tab.PendingRevealEnd);
        tab.RequestReveal(5, 2, 6, 1);
        tab.RequestReveal(5, 2); // a caret-only request replaces the pending range
        Assert.Null(tab.PendingRevealEnd);
    }

    // ---- execution ----

    [Fact]
    public async Task Save_runs_the_save_flow_through_the_registry()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenDirtyAsync(window, path);

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.FileSave, null, Ct));

        Assert.False(tab.IsDirty);
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Open_uses_the_path_argument_or_the_dialog()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        string c = t.Temp.Write("c.md", "c\n");

        await t.App.Commands.ExecuteAsync(CommandIds.FileOpen, a, Ct);
        Assert.Empty(t.Dialogs.OpenRequests);

        t.Dialogs.OpenAnswers.Enqueue([b, c]);
        await t.App.Commands.ExecuteAsync(CommandIds.FileOpen, null, Ct);
        Assert.Equal(["a.md", "b.md", "c.md"], t.App.Windows.Single().Tabs.Select(x => x.Title));
        Assert.Equal("Supported documents", t.Dialogs.OpenRequests.Single().Filters[0].Name);

        // Cancelled dialog: empty answer, nothing opens.
        await t.App.Commands.ExecuteAsync(CommandIds.FileOpen, null, Ct);
        Assert.Equal(3, t.App.Windows.Single().Tabs.Count);
    }

    [Fact]
    public async Task Open_recent_needs_a_path_argument_and_opens_it()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");

        await Assert.ThrowsAsync<ArgumentException>(() => t.App.Commands.ExecuteAsync(CommandIds.FileOpenRecent, null, Ct));

        await t.App.Commands.ExecuteAsync(CommandIds.FileOpenRecent, a, Ct);
        Assert.Equal("a.md", t.App.MostRecentWindow!.ActiveTab!.Title);
    }

    [Fact]
    public async Task View_cycle_steps_through_the_modes_of_the_format()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(window, t.Temp.Write("a.md", "# a\n"));
        Assert.Equal(ViewMode.Rendered, tab.ViewMode); // view.defaultMode (ADR 0733)
        tab.ViewMode = ViewMode.Raw; // the cycle is checked from Raw

        var seen = new List<ViewMode> { tab.ViewMode };
        for (int i = 0; i < 3; i++)
        {
            await t.App.Commands.ExecuteAsync(CommandIds.ViewCycle, null, Ct);
            seen.Add(tab.ViewMode);
        }

        Assert.Equal([ViewMode.Raw, ViewMode.Rendered, ViewMode.Split, ViewMode.Raw], seen);

        await t.App.Commands.ExecuteAsync(CommandIds.ViewSplit, null, Ct);
        Assert.Equal(ViewMode.Split, tab.ViewMode);
    }

    [Fact]
    public async Task Copy_path_puts_the_full_path_on_the_clipboard()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        await OpenAsync(t.App.NewWindow(), path);

        await t.App.Commands.ExecuteAsync(CommandIds.FileCopyPath, null, Ct);

        Assert.Equal(path, t.Clipboard.Text);
    }

    [Fact]
    public async Task Close_commands_use_the_batched_prompt_and_exit_goes_through_the_app()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyAsync(window, a);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        await t.App.Commands.ExecuteAsync(CommandIds.FileClose, null, Ct);
        Assert.Single(window.Tabs);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        await t.App.Commands.ExecuteAsync(CommandIds.FileCloseWindow, null, Ct);
        Assert.False(window.IsClosed);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);
        await t.App.Commands.ExecuteAsync(CommandIds.FileExit, null, Ct);
        Assert.Empty(t.App.Windows);
        Assert.Equal(3, t.Dialogs.UnsavedPrompts.Count);
    }

    [Fact]
    public void Format_info_maps_extensions_case_insensitively_with_a_plain_text_fallback()
    {
        Assert.Equal(FormatKind.Markdown, FormatInfo.FromPath(@"C:\x\README.MD").Kind);
        Assert.Equal(FormatKind.Markdown, FormatInfo.FromPath("a.mdx").Kind);
        Assert.Equal(FormatKind.Html, FormatInfo.FromPath("a.htm").Kind);
        Assert.Equal(FormatKind.LaTeX, FormatInfo.FromPath("paper.tex").Kind);
        Assert.Equal("tsv", FormatInfo.FromPath("a.tsv").LanguageId);
        Assert.Equal((FormatKind.Log, "log", ".log"), Log("run.LOG"));
        Assert.Equal((FormatKind.Log, "jsonl", ".jsonl"), Log("run.jsonl"));
        Assert.Equal((FormatKind.Log, "jsonl", ".jsonl"), Log("run.ndjson"));
        Assert.Equal((FormatKind.Notebook, "ipynb", ".ipynb"), Log("Analysis.IPYNB"));
        Assert.Equal(FormatKind.Text, FormatInfo.FromPath("a.weird").Kind);
        Assert.Equal(FormatKind.Text, FormatInfo.FromPath(null).Kind);
        Assert.Equal(".md", FormatInfo.Untitled.DefaultExtension);

        static (FormatKind Kind, string Language, string Extension) Log(string name)
        {
            FormatInfo info = FormatInfo.FromPath(name);
            return (info.Kind, info.LanguageId, info.DefaultExtension);
        }
    }

    // ---- Format Markdown Table (folio-7aq.15, ADR 0243) ----

    [Fact]
    public async Task Format_table_is_enabled_for_a_writable_markdown_tab_in_an_editor_view_and_asks_the_editor()
    {
        using var t = new TestApp();
        Assert.False(Enabled(t, CommandIds.MarkdownFormatTable));

        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "| a |\n|-|\n| 1 |\n"), Ct);
        window.ActiveTab!.ViewMode = ViewMode.Raw; // an editor view; the file opened Rendered by default (ADR 0733)
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.True(Enabled(t, CommandIds.MarkdownFormatTable));
        Assert.Null(t.App.Commands.Commands.Single(c => c.Id == CommandIds.MarkdownFormatTable).DefaultGesture);

        var requested = new List<string>();
        window.ActiveTab!.EditorActionRequested += (_, e) => requested.Add(e.Action);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.MarkdownFormatTable, null, Ct));
        Assert.Equal([EditorActions.FormatTable], requested);

        window.ActiveTab.ViewMode = ViewMode.Rendered;
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.False(Enabled(t, CommandIds.MarkdownFormatTable));
        window.ActiveTab.ViewMode = ViewMode.Split;
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.True(Enabled(t, CommandIds.MarkdownFormatTable));
    }

    [Fact]
    public async Task Format_table_is_disabled_for_non_markdown_and_read_only_tabs()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.txt", "| a |\n|-|\n"), Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.False(Enabled(t, CommandIds.MarkdownFormatTable));

        string readOnly = t.Temp.Write("ro.md", "| a |\n|-|\n");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        try
        {
            await window.OpenDocumentAsync(readOnly, Ct);
            await window.ActiveTab!.RefreshFileAttributesAsync();
            t.App.Commands.NotifyAllEnabledChanged();
            Assert.False(Enabled(t, CommandIds.MarkdownFormatTable));
        }
        finally
        {
            File.SetAttributes(readOnly, FileAttributes.Normal);
        }
    }

    // ---- Toggle Outline (folio-y2u.7, ADR 0534) ----

    [Fact]
    public async Task Toggle_outline_is_enabled_for_markdown_html_and_latex_and_asks_the_editor_page()
    {
        using var t = new TestApp();
        Assert.False(Enabled(t, CommandIds.ViewToggleOutline));
        Assert.Null(t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewToggleOutline).DefaultGesture);

        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.txt", "# not markdown\n"), Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.False(Enabled(t, CommandIds.ViewToggleOutline));
        await window.OpenDocumentAsync(t.Temp.Write("paper.tex", "\\section{A}\n"), Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.True(Enabled(t, CommandIds.ViewToggleOutline)); // LaTeX sections are listed (folio-06s.4)
        DocumentTabViewModel tex = window.ActiveTab!;
        Assert.True(tex.HasOutline);
        Assert.False(window.Tabs[0].HasOutline); // doc.txt

        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "# A\n"), Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.True(Enabled(t, CommandIds.ViewToggleOutline));
        var requested = new List<bool?>();
        DocumentTabViewModel md = window.ActiveTab!;
        md.OutlineToggleRequested += (_, e) => requested.Add(e.Open);
        md.ViewMode = ViewMode.Rendered; // the Markdown page shows its outline in every mode
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewToggleOutline, null, Ct));
        Assert.Equal([(bool?)null], requested);
        Assert.Equal(ViewMode.Rendered, md.ViewMode);

        // An HTML tab in Rendered shows no editor page (ADR 0406): the command switches it to Split and opens the panel.
        await window.OpenDocumentAsync(t.Temp.Write("page.html", "<h1>A</h1>\n"), Ct);
        DocumentTabViewModel html = window.ActiveTab!;
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.True(Enabled(t, CommandIds.ViewToggleOutline));
        html.OutlineToggleRequested += (_, e) => requested.Add(e.Open);
        html.ViewMode = ViewMode.Rendered;
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewToggleOutline, null, Ct));
        Assert.Equal(ViewMode.Split, html.ViewMode);
        Assert.Equal([null, true], requested);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewToggleOutline, null, Ct));
        Assert.Equal(ViewMode.Split, html.ViewMode);
        Assert.Equal([null, true, null], requested); // in Split it toggles
    }

    [Fact]
    public async Task A_preview_heading_reveal_reaches_only_html_tabs_and_rejects_bad_positions()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("page.html", "<h1>A</h1>\n"), Ct);
        DocumentTabViewModel html = window.ActiveTab!;
        var seen = new List<(int, int)>();
        html.PreviewHeadingRevealRequested += (_, e) => seen.Add((e.HeadingIndex, e.Line));
        html.RequestPreviewHeadingReveal(3, 40);
        Assert.Equal([(3, 40)], seen);
        Assert.Throws<ArgumentOutOfRangeException>(() => html.RequestPreviewHeadingReveal(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => html.RequestPreviewHeadingReveal(0, 0));

        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "# A\n"), Ct);
        DocumentTabViewModel md = window.ActiveTab!;
        md.PreviewHeadingRevealRequested += (_, e) => seen.Add((e.HeadingIndex, e.Line));
        md.RequestPreviewHeadingReveal(0, 1); // Markdown previews are the page's own (ADR 0531)
        Assert.Equal([(3, 40)], seen);
    }
}
