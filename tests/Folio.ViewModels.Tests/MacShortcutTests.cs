using Folio.Core.Bridge.Protocol;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The shortcuts Folio has on a Mac, as the owner approved them (folio-kgc.4, ADR 0871). They run on every platform: the shell says whose keyboard it is.</summary>
public sealed class MacShortcutTests
{
    private const ShortcutPlatform Mac = ShortcutPlatform.Mac;

    private static ShortcutOverrides Overrides(string id, string value) => ShortcutOverrides.From([new ShortcutOverride(id, value)]);

    [Fact]
    public void Every_command_has_the_approved_shortcut_and_no_other_command_has_one()
    {
        var approved = new Dictionary<string, string>
        {
            [CommandIds.FileNew] = "⌘N", [CommandIds.FileNewWindow] = "⇧⌘N", [CommandIds.FileOpen] = "⌘O",
            [CommandIds.FileSave] = "⌘S", [CommandIds.FileSaveAs] = "⇧⌘S", [CommandIds.FileSaveAll] = "⌥⌘S",
            [CommandIds.FileClose] = "⌘W", [CommandIds.FileCloseWindow] = "⇧⌘W", [CommandIds.FileCopyPath] = "⇧⌘C", [CommandIds.FilePrint] = "⌃⌘P",
            [CommandIds.EditUndo] = "⌘Z", [CommandIds.EditRedo] = "⇧⌘Z", [CommandIds.EditCut] = "⌘X", [CommandIds.EditCopy] = "⌘C",
            [CommandIds.EditPaste] = "⌘V", [CommandIds.EditSelectAll] = "⌘A", [CommandIds.EditAddComment] = "⌃⌘Y",
            [CommandIds.SearchFind] = "⌘F", [CommandIds.SearchFindNext] = "⌘G", [CommandIds.SearchFindPrevious] = "⇧⌘G", [CommandIds.SearchReplace] = "⌥⌘F",
            [CommandIds.SearchFindInFiles] = "⇧⌘F", [CommandIds.SearchReplaceInFiles] = "⇧⌘H",
            [CommandIds.AppQuickOpen] = "⌘P", [CommandIds.AppCommandPalette] = "⇧⌘P", [CommandIds.AppSettings] = "⌘,", [CommandIds.HelpUserGuide] = "⌘?",
            [CommandIds.ViewRaw] = "⌘1", [CommandIds.ViewRendered] = "⌘2", [CommandIds.ViewSplit] = "⌘3", [CommandIds.ViewCycle] = "⇧⌘V",
            [CommandIds.ViewZoomIn] = "⌘+", [CommandIds.ViewZoomOut] = "⌘-", [CommandIds.ViewZoomReset] = "⌘0", [CommandIds.ViewShowInPdf] = "⇧⌘J",
            [CommandIds.ViewHistory] = "⌃⌘H", [CommandIds.ViewToggleOutline] = "⌃⌘O", [CommandIds.ViewActivity] = "⌃⌘A", [CommandIds.ViewProblems] = "⌃⌘M", [CommandIds.ViewInbox] = "⌃⌘I",
            [CommandIds.ViewNextChange] = "F8", [CommandIds.ViewPreviousChange] = "⇧F8",
            [CommandIds.TabNext] = "⌃Tab", [CommandIds.TabPrevious] = "⌃⇧Tab", [CommandIds.TabMoveLeft] = "⌃⌘←", [CommandIds.TabMoveRight] = "⌃⌘→",
            [CommandIds.WindowFocusNextRegion] = "F6", [CommandIds.WindowFocusPreviousRegion] = "⇧F6",
            [CommandIds.WorkspaceRename] = "F2", [CommandIds.WorkspaceDelete] = "⌘Delete",
        };
        using var t = new TestApp(Mac);

        Assert.Equal(
            approved.Select(p => $"{p.Key} {p.Value}").Order(StringComparer.Ordinal),
            t.App.Commands.Commands.Where(c => c.ShownShortcut is not null).Select(c => $"{c.Id} {Gesture.ToDisplayText(c.ShownShortcut!, Mac)}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_same_commands_have_a_shortcut_on_both_and_the_scoped_ones_stay_scoped()
    {
        using var windows = new TestApp();
        using var mac = new TestApp(Mac);
        static IEnumerable<string> Shape(TestApp t) => t.App.Commands.Commands.Select(c => $"{c.Id} {c.DefaultGesture is not null} {c.ScopedGesture is not null} {c.GestureScope}");
        string outline = $"{CommandIds.ViewToggleOutline} "; // on Windows a key of the page, on a Mac the command's (ADR 0897)
        Assert.Equal(Shape(windows).Where(c => !c.StartsWith(outline, StringComparison.Ordinal)), Shape(mac).Where(c => !c.StartsWith(outline, StringComparison.Ordinal)));
        Assert.True(windows.App.Commands.TryGet(CommandIds.ViewToggleOutline, out FolioCommand? command));
        Assert.Null(command!.DefaultGesture);
        Assert.All(MacShortcuts.All.Keys, id => Assert.True(mac.App.Commands.TryGet(id, out _), id));
    }

    [Fact]
    public void A_shortcut_the_user_gave_another_command_wins_over_the_outlines_default()
    {
        using var t = new TestApp(Mac);
        ResolvedShortcuts r = ShortcutResolver.Resolve(t.App.Commands.Commands, ShortcutOverrides.From([new ShortcutOverride(CommandIds.WorkspaceToggleSidebar, "Ctrl+Win+O")]), Mac);
        Assert.Equal(("Ctrl+Win+O", null), (r.Effective[CommandIds.WorkspaceToggleSidebar], r.Effective[CommandIds.ViewToggleOutline]));
    }

    [Fact]
    public void The_defaults_do_not_collide_and_pass_the_rules_and_the_scoped_keys_are_refused()
    {
        using var t = new TestApp(Mac);
        IReadOnlyList<FolioCommand> all = t.App.Commands.Commands;
        string[] keys = [.. all.Where(c => c.ShownShortcut is not null).Select(c => Gesture.Identity(c.ShownShortcut!))];
        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (FolioCommand command in all)
        {
            if (command.DefaultGesture is { } gesture) Assert.False(ShortcutPolicy.Check(gesture, all, Mac).IsRefused, command.Id);
            if (command.ScopedGesture is { } scoped) Assert.True(ShortcutPolicy.Check(scoped, all, Mac).IsRefused, command.Id);
        }

        Assert.Empty(ShortcutResolver.Resolve(all, ShortcutOverrides.Empty, Mac).Problems);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Shift+Win+S", "⌃⌥⇧⌘S")]
    [InlineData("Ctrl+Slash", "⌘/")]
    [InlineData("Ctrl+Shift+Slash", "⌘?")]
    [InlineData("Alt+Enter", "⌥Return")]
    [InlineData("Ctrl+Delete", "⌘Forward Delete")]
    [InlineData("Ctrl+Equals", "⌘=")]
    [InlineData("Win+PageUp", "⌃Page Up")]
    [InlineData("F6", "F6")]
    public void A_gesture_is_shown_with_the_symbols_of_the_menus(string gesture, string shown) => Assert.Equal(shown, Gesture.ToDisplayText(gesture, Mac));

    [Theory]
    [InlineData("cmd+s", "Ctrl+S")]
    [InlineData("Shift+Command+Option+k", "Ctrl+Alt+Shift+K")]
    [InlineData("Control+J", "Ctrl+J")] // as in a file written on Windows
    public void Mac_names_of_the_keys_are_read(string typed, string gesture) => Assert.Equal(gesture, Gesture.Normalize(typed, Mac));

    [Fact]
    public void Windows_does_not_read_Mac_names() => Assert.Null(Gesture.Normalize("Cmd+S"));

    // ---- what may be chosen ----

    [Theory]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Alt+K")] // types a character
    [InlineData("Alt+Shift+O")]
    [InlineData("Alt+Up")]
    [InlineData("Enter")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Ctrl+Alt+Escape")]
    [InlineData("Ctrl+Left")]
    [InlineData("Ctrl+Shift+Down")]
    [InlineData("Ctrl+Backspace")]
    [InlineData("Win+K")]
    [InlineData("Shift+Win+A")]
    [InlineData("Win+Backspace")]
    [InlineData("Win+Up")]
    [InlineData("Ctrl+Q")]
    [InlineData("Ctrl+H")]
    [InlineData("Ctrl+Alt+H")]
    [InlineData("Ctrl+M")]
    [InlineData("Ctrl+Backquote")]
    [InlineData("Ctrl+Win+F")]
    [InlineData("Ctrl+Tab")]
    [InlineData("Ctrl+Space")]
    [InlineData("Ctrl+Shift+4")]
    [InlineData("F11")]
    [InlineData("Alt+Enter")]
    [InlineData("Ctrl+Enter")]
    public void Keys_that_break_typing_or_the_system_are_refused_with_a_reason(string gesture)
    {
        ShortcutCheck check = ShortcutPolicy.Check(gesture, [], Mac);
        Assert.True(check.IsRefused);
        Assert.StartsWith(gesture.EndsWith("Escape", StringComparison.Ordinal) ? "Escape" : Gesture.ToDisplayText(gesture, Mac), check.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ctrl+B")]
    [InlineData("Shift+Win+M")]
    [InlineData("Ctrl+Alt+Up")]
    [InlineData("Shift+Win+Left")]
    [InlineData("Ctrl+Alt+C")]
    [InlineData("Ctrl+R")]
    [InlineData("Ctrl+Shift+A")]
    [InlineData("Alt+Win+K")]
    public void Keys_the_editor_or_macOS_may_use_are_allowed_with_a_warning(string gesture)
    {
        ShortcutCheck check = ShortcutPolicy.Check(gesture, [], Mac);
        Assert.False(check.IsRefused);
        Assert.NotNull(check.Message);
    }

    [Theory]
    [InlineData("Ctrl+J")]
    [InlineData("Ctrl+Win+K")]
    [InlineData("Win+1")]
    [InlineData("Alt+F9")]
    [InlineData("F10")]
    public void Other_keys_are_fine(string gesture) => Assert.Equal(ShortcutCheck.Fine, ShortcutPolicy.Check(gesture, [], Mac));

    // ---- what the page gets ----

    [Fact]
    public void Every_allowed_key_has_a_chord_the_page_can_forward()
    {
        string[] modifiers = ["Ctrl", "Alt", "Shift", "Win"];
        string[] keys = [.. Enumerable.Range('A', 26).Select(c => ((char)c).ToString()), .. Enumerable.Range(0, 10).Select(d => $"{d}"), .. Enumerable.Range(1, 24).Select(f => $"F{f}"), .. Gesture.NamedKeys];
        foreach (int mask in Enumerable.Range(0, 16))
        {
            foreach (string key in keys)
            {
                string gesture = string.Join('+', [.. modifiers.Where((_, i) => (mask & (1 << i)) != 0), key]);
                Assert.Equal(gesture, Gesture.Normalize(gesture, Mac));
                if (!ShortcutPolicy.Check(gesture, [], Mac).IsRefused) Assert.NotNull(EditorShortcuts.ToChord(gesture, Mac));
            }
        }
    }

    [Fact]
    public void The_page_gets_Command_as_Ctrl_and_Control_as_Win()
    {
        using var t = new TestApp(Mac);
        IReadOnlyList<ForwardedShortcut> table = EditorShortcuts.FromCommands(t.App.Commands.Commands);
        string Chord(string id) => Assert.Single(table, s => s.CommandId == id).Chord;
        Assert.Equal("Ctrl+KeyS", Chord(CommandIds.FileSave));
        Assert.Equal("Ctrl+Win+KeyH", Chord(CommandIds.ViewHistory));
        Assert.Equal("Shift+Win+Tab", Chord(CommandIds.TabPrevious));
        Assert.Equal("Ctrl+Win+ArrowLeft", Chord(CommandIds.TabMoveLeft));
        Assert.DoesNotContain(table, s => s.CommandId.Length == 0); // the zoom keys are the page's
    }

    // ---- one settings file ----

    [Fact]
    public void A_key_with_Control_works_on_the_Mac_and_leaves_Windows_with_its_default()
    {
        using var mac = new TestApp(Mac);
        using var windows = new TestApp();
        ShortcutOverrides file = Overrides(CommandIds.FileSave, "Ctrl+Win+K");
        Assert.Equal("Ctrl+Win+K", ShortcutResolver.Resolve(mac.App.Commands.Commands, file, Mac).Effective[CommandIds.FileSave]);
        ResolvedShortcuts there = ShortcutResolver.Resolve(windows.App.Commands.Commands, file);
        Assert.Equal("Ctrl+S", there.Effective[CommandIds.FileSave]);
        Assert.Single(there.Problems);
    }

    [Fact]
    public void Messages_and_the_palette_name_the_keys_of_the_Mac()
    {
        using var t = new TestApp(Mac);
        var registry = (CommandRegistry)t.App.Commands;
        registry.ApplyShortcuts(Overrides(CommandIds.FileSave, "Ctrl+Q"));
        Assert.Contains("⌘Q quits Folio on a Mac", Assert.Single(registry.Shortcuts.Problems).Message, StringComparison.Ordinal);

        var palette = new CommandPaletteViewModel(registry);
        Assert.Equal("⌘S", palette.Items.Single(i => i.Id == CommandIds.FileSave).GestureText);
        Assert.Equal($"⌘Delete ({FolioCommand.FolderTreeScope})", palette.Items.Single(i => i.Id == CommandIds.WorkspaceDelete).GestureText);

        WindowViewModel window = t.App.NewWindow();
        Assert.Contains("⌘Z", window.FindInFiles.Replace.UndoToolTip, StringComparison.Ordinal);
    }
}
