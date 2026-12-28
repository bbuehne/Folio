using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

public sealed class CommandPaletteTests
{
    private sealed class FakePalettePresenter : ICommandPalettePresenter
    {
        public List<CommandPaletteViewModel> Shown { get; } = [];

        public void Show(CommandPaletteViewModel viewModel) => Shown.Add(viewModel);
    }

    private static FolioCommand Command(string id, string name, string category, string? gesture = null, Func<bool>? canExecute = null, Action? run = null) =>
        new(id, name, category, gesture, (_, _) =>
        {
            run?.Invoke();
            return Task.CompletedTask;
        }, canExecute);

    private static CommandRegistry RegistryOf(params FolioCommand[] commands)
    {
        var registry = new CommandRegistry();
        foreach (FolioCommand c in commands)
        {
            registry.Register(c);
        }

        return registry;
    }

    // ---- listing ----

    [Fact]
    public void A_blank_query_lists_every_registered_command_with_its_shortcut()
    {
        using var t = new TestApp();
        var palette = new CommandPaletteViewModel(t.App.Commands);

        Assert.Equal(t.App.Commands.Commands.Select(c => c.Id), palette.Items.Select(i => i.Id));
        PaletteItem save = palette.Items.Single(i => i.Id == CommandIds.FileSave);
        Assert.Equal("Ctrl+S", save.GestureText);
        Assert.Equal(string.Empty, palette.Items.Single(i => i.Id == CommandIds.FileRevert).GestureText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_command_the_shell_does_not_offer_is_not_listed_and_not_found(bool shortcutsOnly)
    {
        using var t = new TestApp();
        var presenter = new FakePalettePresenter();
        t.App.AttachCommandPalette(presenter);
        t.App.OffersCommand = id => id is CommandIds.FileSave or CommandIds.FileRevert;

        t.App.ShowCommandPalette(shortcutsOnly);

        CommandPaletteViewModel palette = Assert.Single(presenter.Shown);
        string[] expected = shortcutsOnly ? [CommandIds.FileSave] : [CommandIds.FileRevert, CommandIds.FileSave];
        Assert.Equal(expected, palette.Items.Select(i => i.Id).Order(StringComparer.Ordinal));
        palette.Query = "Save As";
        Assert.DoesNotContain(palette.Items, i => i.Id == CommandIds.FileSaveAs);
    }

    [Fact]
    public void Shortcuts_that_work_in_one_part_of_the_window_are_listed_with_where_they_work()
    {
        using var t = new TestApp();
        var palette = new CommandPaletteViewModel(t.App.Commands);

        PaletteItem rename = palette.Items.Single(i => i.Id == CommandIds.WorkspaceRename);
        Assert.Equal("F2 (in the folder tree)", rename.GestureText);
        Assert.StartsWith("Workspace: Rename..., F2 (in the folder tree)", rename.AccessibleName, StringComparison.Ordinal);
        Assert.Equal("Delete (in the folder tree)", palette.Items.Single(i => i.Id == CommandIds.WorkspaceDelete).GestureText);

        // A scoped shortcut is never a window-wide one: the shell binds DefaultGesture on the window.
        Assert.All(t.App.Commands.Commands.Where(c => c.ScopedGesture is not null), c => Assert.Null(c.DefaultGesture));
    }

    [Fact]
    public void A_scoped_shortcut_must_be_a_canonical_gesture() =>
        Assert.Throws<ArgumentException>(() => new FolioCommand("a.one", "One", "A", null, (_, _) => Task.CompletedTask) { ScopedGesture = "ctrl+f2" });

    [Fact]
    public void Commands_registered_after_the_palette_was_built_appear_on_refresh_without_palette_changes()
    {
        CommandRegistry registry = RegistryOf(Command("a.one", "One", "A"));
        var palette = new CommandPaletteViewModel(registry);
        Assert.Single(palette.Items);

        registry.Register(Command("m5.later", "Added In A Later Milestone", "Later"));
        palette.Refresh();

        Assert.Contains(palette.Items, i => i.Id == "m5.later");
    }

    [Theory]
    [InlineData("Comma", "Ctrl+,")]
    [InlineData("S", "Ctrl+S")]
    [InlineData("Tab", "Ctrl+Tab")]
    public void Gestures_are_shown_the_way_they_are_printed_on_keys(string key, string expected) =>
        Assert.Equal(expected, PaletteItem.FormatGesture("Ctrl+" + key));

    // ---- filtering and ranking ----

    [Fact]
    public void Typing_filters_by_substring_and_ranks_name_prefix_before_word_start_before_inside()
    {
        CommandRegistry registry = RegistryOf(
            Command("t.inside", "Unstable", "Z"),
            Command("t.word", "Close Tab", "Z"),
            Command("t.prefix", "Tab Next", "Z"),
            Command("t.other", "Save", "Z"));
        var palette = new CommandPaletteViewModel(registry) { Query = "tab" };

        Assert.Equal(["t.prefix", "t.word", "t.inside"], palette.Items.Select(i => i.Id));
    }

    [Fact]
    public void Fuzzy_subsequence_finds_abbreviations_but_ranks_below_real_substrings()
    {
        CommandRegistry registry = RegistryOf(
            Command("f.saveAs", "Save As...", "File"),
            Command("f.other", "Visa Saved", "File"));
        var palette = new CommandPaletteViewModel(registry) { Query = "svas" };

        Assert.Equal(["f.saveAs"], palette.Items.Select(i => i.Id));

        palette.Query = "sav";
        Assert.Equal("f.saveAs", palette.Items[0].Id); // prefix beats word start
    }

    [Fact]
    public void Every_word_of_the_query_must_match_and_the_category_and_id_count()
    {
        CommandRegistry registry = RegistryOf(
            Command("view.raw", "Raw View", "View"),
            Command("file.save", "Save", "File"));
        var palette = new CommandPaletteViewModel(registry) { Query = "file save" };
        Assert.Equal(["file.save"], palette.Items.Select(i => i.Id));

        palette.Query = "view raw";
        Assert.Equal(["view.raw"], palette.Items.Select(i => i.Id));

        palette.Query = "file.sa"; // the id
        Assert.Equal(["file.save"], palette.Items.Select(i => i.Id));

        palette.Query = "save zzz";
        Assert.Empty(palette.Items);
        Assert.Null(palette.SelectedItem);
        Assert.Equal("No matching commands", palette.StatusText);
    }

    [Fact]
    public void Matching_ignores_case_and_surrounding_whitespace()
    {
        CommandRegistry registry = RegistryOf(Command("file.save", "Save", "File"));
        var palette = new CommandPaletteViewModel(registry) { Query = "  SAVE " };
        Assert.Single(palette.Items);
    }

    // ---- selection ----

    [Fact]
    public void The_first_command_that_can_run_is_selected_and_arrows_wrap()
    {
        CommandRegistry registry = RegistryOf(
            Command("a.off", "Alpha", "A", canExecute: () => false),
            Command("b.on", "Beta", "A"),
            Command("c.on", "Gamma", "A"));
        var palette = new CommandPaletteViewModel(registry);

        Assert.Equal("b.on", palette.SelectedItem?.Id);
        palette.MoveSelection(1);
        Assert.Equal("c.on", palette.SelectedItem?.Id);
        palette.MoveSelection(1);
        Assert.Equal("a.off", palette.SelectedItem?.Id); // wraps, and disabled rows can be highlighted
        palette.MoveSelection(-1);
        Assert.Equal("c.on", palette.SelectedItem?.Id);
    }

    // ---- running ----

    [Fact]
    public async Task Enter_runs_the_selected_command_and_asks_the_palette_to_close_first()
    {
        var order = new List<string>();
        CommandRegistry registry = RegistryOf(Command("a.go", "Go", "A", run: () => order.Add("ran")));
        var palette = new CommandPaletteViewModel(registry);
        palette.CloseRequested += (_, _) => order.Add("closed");

        CommandExecutionResult? result = await palette.RunSelectedAsync(Ct);

        Assert.Equal(CommandExecutionResult.Executed, result);
        Assert.Equal(["closed", "ran"], order);
    }

    [Fact]
    public async Task A_disabled_command_is_listed_as_unavailable_and_does_not_run_or_close()
    {
        bool ran = false, closed = false;
        CommandRegistry registry = RegistryOf(Command("a.off", "Alpha", "A", "Ctrl+Q", () => false, () => ran = true));
        var palette = new CommandPaletteViewModel(registry);
        palette.CloseRequested += (_, _) => closed = true;

        Assert.False(palette.Items[0].IsEnabled);
        Assert.Equal("A: Alpha, Ctrl+Q, unavailable", palette.Items[0].AccessibleName);

        CommandExecutionResult? result = await palette.RunSelectedAsync(Ct);

        Assert.Equal(CommandExecutionResult.Disabled, result);
        Assert.False(ran);
        Assert.False(closed);
        Assert.Contains("unavailable", palette.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_became_disabled_after_the_row_was_built_does_not_run()
    {
        bool allowed = true, ran = false;
        CommandRegistry registry = RegistryOf(Command("a.flip", "Flip", "A", canExecute: () => allowed, run: () => ran = true));
        var palette = new CommandPaletteViewModel(registry);
        Assert.True(palette.Items[0].IsEnabled);

        allowed = false;
        Assert.Equal(CommandExecutionResult.Disabled, await palette.RunSelectedAsync(Ct));
        Assert.False(ran);
    }

    [Fact]
    public async Task Running_with_nothing_selected_does_nothing()
    {
        var palette = new CommandPaletteViewModel(RegistryOf(Command("a.go", "Go", "A"))) { Query = "zzz" };
        Assert.Null(await palette.RunSelectedAsync(Ct));
    }

    [Fact]
    public async Task A_command_that_throws_is_reported_not_rethrown()
    {
        var reported = new List<(string Id, string Message)>();
        CommandRegistry registry = RegistryOf(Command("a.boom", "Boom", "A", run: () => throw new IOException("disk gone")));
        var palette = new CommandPaletteViewModel(registry, (c, ex) =>
        {
            reported.Add((c.Id, ex.Message));
            return Task.CompletedTask;
        });

        await palette.RunSelectedAsync(Ct);

        Assert.Equal([("a.boom", "disk gone")], reported);
    }

    // ---- wiring into the app ----

    [Fact]
    public async Task The_palette_command_opens_the_palette_on_the_real_registry_and_is_disabled_until_a_shell_attaches()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.AppCommandPalette, out FolioCommand? command));
        Assert.Equal("Ctrl+Shift+P", command!.DefaultGesture);
        Assert.False(command.IsEnabled);
        Assert.Equal(CommandExecutionResult.Disabled, await t.App.Commands.ExecuteAsync(CommandIds.AppCommandPalette, null, Ct));

        var presenter = new FakePalettePresenter();
        t.App.AttachCommandPalette(presenter);
        Assert.True(command.IsEnabled);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.AppCommandPalette, null, Ct));

        CommandPaletteViewModel shown = Assert.Single(presenter.Shown);
        Assert.Contains(shown.Items, i => i.Id == CommandIds.AppCommandPalette && i.GestureText == "Ctrl+Shift+P");
        Assert.Contains(shown.Items, i => i.Id == CommandIds.FileSave && !i.IsEnabled); // no tab yet: listed, disabled
    }

    [Fact]
    public async Task Running_a_command_from_the_palette_has_its_effect()
    {
        using var t = new TestApp();
        t.App.AttachCommandPalette(new FakePalettePresenter());
        var palette = new CommandPaletteViewModel(t.App.Commands) { Query = "new window" };

        Assert.Equal(CommandIds.FileNewWindow, palette.SelectedItem?.Id);
        await palette.RunSelectedAsync(Ct);

        Assert.Single(t.App.Windows);
    }

    [Fact]
    public void Attaching_a_second_palette_presenter_is_refused()
    {
        using var t = new TestApp();
        t.App.AttachCommandPalette(new FakePalettePresenter());
        Assert.Throws<InvalidOperationException>(() => t.App.AttachCommandPalette(new FakePalettePresenter()));
    }

    // ---- shortcuts ----

    [Fact]
    public void The_common_commands_have_shortcuts_that_do_not_collide_with_each_other_or_with_reserved_editor_keys()
    {
        using var t = new TestApp();
        IReadOnlyDictionary<string, string?> gestures = t.App.Commands.Commands.ToDictionary(c => c.Id, c => c.DefaultGesture);

        Assert.Equal("Ctrl+Shift+P", gestures[CommandIds.AppCommandPalette]);
        Assert.Equal("Ctrl+1", gestures[CommandIds.ViewRaw]);
        Assert.Equal("Ctrl+2", gestures[CommandIds.ViewRendered]);
        Assert.Equal("Ctrl+3", gestures[CommandIds.ViewSplit]);
        Assert.Equal("Ctrl+Shift+C", gestures[CommandIds.FileCopyPath]);
        Assert.Equal("Ctrl+P", gestures[CommandIds.AppQuickOpen]); // Quick Open (folio-y2u.3) now owns Ctrl+P
        Assert.Single(gestures.Values, g => g == "Ctrl+P");

        Assert.Equal("Ctrl+Shift+F", gestures[CommandIds.SearchFindInFiles]); // SPEC 5.7, folio-y2u.6: the key it was reserved for
        Assert.Single(gestures.Values, g => g == "Ctrl+Shift+F");

        // The zoom keys were reserved for the zoom commands: folio-4x5.16 (ADR 0734) registers them, once each.
        Assert.Equal("Ctrl+Plus", gestures[CommandIds.ViewZoomIn]);
        Assert.Equal("Ctrl+Minus", gestures[CommandIds.ViewZoomOut]);
        Assert.Equal("Ctrl+0", gestures[CommandIds.ViewZoomReset]);
        Assert.Single(gestures.Values, g => g is "Ctrl+Plus" or "Ctrl+Equals");
        Assert.Single(gestures.Values, g => g == "Ctrl+Minus");
        Assert.Single(gestures.Values, g => g == "Ctrl+0");

        // Find and Replace (folio-6ov, ADR 0824) own Ctrl+F, F3, Shift+F3 and Ctrl+H, once each. In the editor they open
        // Monaco's own find and replace widget (the page asks it through editor.action), so the editor keeps its behaviour.
        Assert.Equal("Ctrl+F", gestures[CommandIds.SearchFind]);
        Assert.Equal("F3", gestures[CommandIds.SearchFindNext]);
        Assert.Equal("Shift+F3", gestures[CommandIds.SearchFindPrevious]);
        Assert.Equal("Ctrl+H", gestures[CommandIds.SearchReplace]);
        foreach (string key in (string[])["Ctrl+F", "F3", "Shift+F3", "Ctrl+H"])
        {
            Assert.Single(gestures.Values, g => g == key);
        }

        // The editor's other own keys stay with the page.
        string[] reserved = ["Ctrl+B", "Ctrl+I", "Ctrl+K", "Ctrl+Z", "Ctrl+Y"];
        foreach (string key in reserved)
        {
            Assert.DoesNotContain(key, gestures.Values);
        }
    }
}
