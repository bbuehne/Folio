using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Defaults plus overrides give one shortcut per command, whatever the file holds, and the rules for what may be chosen (folio-cb6, ADR 0866).</summary>
public sealed class ShortcutResolverTests
{
    private static FolioCommand Command(string id, string? gesture = null, string? scoped = null) =>
        new(id, "Name of " + id, "Test", gesture, (_, _) => Task.CompletedTask) { ScopedGesture = scoped, GestureScope = scoped is null ? null : FolioCommand.FolderTreeScope };

    private static readonly FolioCommand[] Commands =
    [
        Command("b.save", "Ctrl+S"), Command("a.open", "Ctrl+O"), Command("c.plain"), Command("d.zoom", "Ctrl+Plus"), Command("e.rename", scoped: "F2"),
    ];

    private static ShortcutOverrides Overrides(params (string Id, string Value)[] items) => ShortcutOverrides.From(items.Select(i => new ShortcutOverride(i.Id, i.Value)));

    private static ResolvedShortcuts Resolve(params (string Id, string Value)[] items) => ShortcutResolver.Resolve(Commands, Overrides(items));

    [Fact]
    public void Without_overrides_every_command_has_its_default()
    {
        ResolvedShortcuts r = Resolve();
        Assert.Equal(("Ctrl+S", "Ctrl+O", null, null), (r.Effective["b.save"], r.Effective["a.open"], r.Effective["c.plain"], r.Effective["e.rename"]));
        Assert.Empty(r.Problems);
    }

    [Fact]
    public void An_override_replaces_the_default_and_none_removes_it()
    {
        ResolvedShortcuts r = Resolve(("b.save", "Ctrl+Alt+K"), ("a.open", "none"), ("c.plain", "Ctrl+S"));
        Assert.Equal(("Ctrl+Alt+K", null, "Ctrl+S"), (r.Effective["b.save"], r.Effective["a.open"], r.Effective["c.plain"]));
        Assert.Empty(r.Problems);
    }

    [Fact]
    public void Hand_typed_values_are_read_leniently()
    {
        ResolvedShortcuts r = Resolve(("b.save", " shift + control+pageup"), ("a.open", "NONE"));
        Assert.Equal("Ctrl+Shift+PageUp", r.Effective["b.save"]);
        Assert.Null(r.Effective["a.open"]);
        Assert.Empty(r.Problems);
    }

    [Fact]
    public void An_unknown_command_is_ignored() => Assert.Empty(Resolve(("z.future", "Ctrl+S")).Problems);

    [Theory]
    [InlineData("nonsense")]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Ctrl+S")]
    [InlineData("S")] // breaks typing
    [InlineData("Win+S")]
    [InlineData("F2")] // the folder tree's
    public void A_value_that_cannot_be_used_leaves_the_default_and_is_reported(string value)
    {
        ResolvedShortcuts r = Resolve(("b.save", value));
        Assert.Equal("Ctrl+S", r.Effective["b.save"]);
        Assert.Equal("b.save", Assert.Single(r.Problems).CommandId);
    }

    [Fact]
    public void A_value_that_is_not_text_is_reported()
    {
        ResolvedShortcuts r = ShortcutResolver.Resolve(Commands, ShortcutOverrides.From([new ShortcutOverride("b.save", "[1]", IsText: false)]));
        Assert.Equal("Ctrl+S", r.Effective["b.save"]);
        Assert.Single(r.Problems);
    }

    [Fact]
    public void Of_two_overrides_on_one_key_the_first_id_wins_in_any_file_order()
    {
        foreach (ResolvedShortcuts r in new[] { Resolve(("b.save", "Ctrl+J"), ("a.open", "Ctrl+J")), Resolve(("a.open", "Ctrl+J"), ("b.save", "Ctrl+J")) })
        {
            Assert.Equal(("Ctrl+J", null), (r.Effective["a.open"], r.Effective["b.save"]));
            Assert.Contains("Name of a.open", Assert.Single(r.Problems).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_override_wins_over_the_default_of_another_command()
    {
        ResolvedShortcuts r = Resolve(("c.plain", "Ctrl+O"));
        Assert.Equal(("Ctrl+O", null), (r.Effective["c.plain"], r.Effective["a.open"]));
        Assert.Equal("a.open", Assert.Single(r.Problems).CommandId);
    }

    [Fact]
    public void Plus_and_Equals_are_one_key()
    {
        ResolvedShortcuts r = Resolve(("c.plain", "Ctrl+Equals"));
        Assert.Null(r.Effective["d.zoom"]);
    }

    [Fact]
    public void A_scoped_key_cannot_be_changed()
    {
        ResolvedShortcuts r = Resolve(("e.rename", "Ctrl+J"));
        Assert.Null(r.Effective["e.rename"]);
        Assert.Single(r.Problems);
    }

    // ---- the registry ----

    [Fact]
    public void The_registry_tells_its_listeners_once_when_all_commands_have_their_new_shortcut()
    {
        var registry = new CommandRegistry();
        foreach (FolioCommand c in new[] { Command("a", "Ctrl+O"), Command("b", "Ctrl+S") }) registry.Register(c);
        var seen = new List<string>();
        registry.ShortcutsChanged += (_, _) => seen.Add(string.Join(',', registry.Commands.Select(c => c.Shortcut ?? "-")));

        Assert.True(registry.ApplyShortcuts(Overrides(("a", "Ctrl+S"), ("b", "Ctrl+O"))));
        Assert.False(registry.ApplyShortcuts(Overrides(("b", "Ctrl+O"), ("a", "Ctrl+S"))));
        Assert.True(registry.ApplyShortcuts(ShortcutOverrides.Empty));

        Assert.Equal(["Ctrl+S,Ctrl+O", "Ctrl+O,Ctrl+S"], seen);
        Assert.Equal(["Ctrl+O", "Ctrl+S"], registry.Commands.Select(c => c.DefaultGesture));
    }

    [Fact]
    public void A_command_registered_later_gets_its_override()
    {
        var registry = new CommandRegistry();
        registry.ApplyShortcuts(Overrides(("later", "Ctrl+J")));
        registry.Register(Command("later", "Ctrl+S"));
        Assert.True(registry.TryGet("later", out FolioCommand? later));
        Assert.Equal("Ctrl+J", later!.Shortcut);
    }

    // ---- what may be chosen ----

    [Theory]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Shift+5")]
    [InlineData("Comma")]
    [InlineData("Enter")]
    [InlineData("Tab")]
    [InlineData("Shift+Tab")]
    [InlineData("Escape")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Space")]
    [InlineData("Backspace")]
    [InlineData("Ctrl+Backspace")]
    [InlineData("Delete")]
    [InlineData("Left")]
    [InlineData("Ctrl+Shift+Left")]
    [InlineData("Ctrl+Home")]
    [InlineData("Win+E")]
    [InlineData("Ctrl+Win+E")]
    [InlineData("Alt+F4")]
    [InlineData("Alt+Tab")]
    [InlineData("Alt+Space")]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("F10")]
    [InlineData("Alt+Shift+O")]
    public void Keys_that_break_typing_or_the_system_are_refused_with_a_reason(string gesture)
    {
        ShortcutCheck check = ShortcutPolicy.Check(gesture, []);
        Assert.True(check.IsRefused);
        Assert.False(string.IsNullOrWhiteSpace(check.Message));
    }

    [Theory]
    [InlineData("Ctrl+B")]
    [InlineData("Ctrl+I")]
    [InlineData("Ctrl+K")]
    [InlineData("Ctrl+M")]
    [InlineData("Ctrl+D")]
    [InlineData("Alt+Up")]
    [InlineData("Alt+F")]
    [InlineData("F5")]
    public void Keys_the_editor_or_the_menu_uses_are_allowed_with_a_warning(string gesture)
    {
        ShortcutCheck check = ShortcutPolicy.Check(gesture, []);
        Assert.False(check.IsRefused);
        Assert.NotNull(check.Message);
    }

    [Theory]
    [InlineData("Ctrl+J")]
    [InlineData("Ctrl+Alt+K")]
    [InlineData("F9")]
    [InlineData("Shift+F9")]
    [InlineData("Ctrl+Tab")]
    [InlineData("Ctrl+Shift+Comma")]
    public void Other_keys_are_fine(string gesture) => Assert.Equal(ShortcutCheck.Fine, ShortcutPolicy.Check(gesture, []));

    [Fact]
    public void The_app_s_own_defaults_pass_the_rules_and_its_scoped_keys_are_refused()
    {
        using var t = new TestApp();
        foreach (FolioCommand command in t.App.Commands.Commands)
        {
            if (command.DefaultGesture is { } gesture) Assert.False(ShortcutPolicy.Check(gesture, t.App.Commands.Commands).IsRefused, command.Id);
            if (command.ScopedGesture is { } scoped) Assert.True(ShortcutPolicy.Check(scoped, t.App.Commands.Commands).IsRefused, command.Id);
        }

        Assert.Empty(ShortcutResolver.Resolve(t.App.Commands.Commands, ShortcutOverrides.Empty).Problems);
    }

    [Fact]
    public void Every_allowed_key_has_a_chord_the_page_can_forward()
    {
        string[] prefixes = ["", "Ctrl+", "Alt+", "Shift+", "Ctrl+Alt+", "Ctrl+Shift+", "Alt+Shift+", "Ctrl+Alt+Shift+"];
        string[] keys =
        [
            .. Enumerable.Range('A', 26).Select(c => ((char)c).ToString()), .. Enumerable.Range(0, 10).Select(d => $"{d}"), .. Enumerable.Range(1, 24).Select(f => $"F{f}"),
            "Tab", "Enter", "Escape", "Space", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown", "Up", "Down", "Left", "Right", "Plus", "Minus",
            "Comma", "Period", "Slash", "Backslash", "Semicolon", "Quote", "Backquote", "OpenBracket", "CloseBracket", "Equals",
        ];
        foreach (string gesture in prefixes.SelectMany(p => keys.Select(k => p + k)))
        {
            Assert.Equal(gesture, Gesture.Normalize(gesture));
            if (!ShortcutPolicy.Check(gesture, []).IsRefused) Assert.NotNull(EditorShortcuts.ToChord(gesture));
        }
    }

    // ---- what is forwarded ----

    [Fact]
    public void A_zoom_command_with_another_shortcut_gives_the_page_s_zoom_keys_back_to_the_editor()
    {
        using var t = new TestApp();
        Assert.DoesNotContain(EditorShortcuts.FromCommands(t.App.Commands.Commands), s => s.CommandId.Length == 0);

        ((CommandRegistry)t.App.Commands).ApplyShortcuts(Overrides((CommandIds.ViewZoomReset, "Ctrl+J"), (CommandIds.FileSave, "Ctrl+0")));
        IReadOnlyList<Folio.Core.Bridge.Protocol.ForwardedShortcut> table = EditorShortcuts.FromCommands(t.App.Commands.Commands);

        Assert.Equal(["Ctrl+Numpad0"], table.Where(s => s.CommandId.Length == 0).Select(s => s.Chord));
        Assert.Equal(CommandIds.FileSave, Assert.Single(table, s => s.Chord == "Ctrl+Digit0").CommandId);
        Assert.Equal(CommandIds.ViewZoomReset, Assert.Single(table, s => s.Chord == "Ctrl+KeyJ").CommandId);
    }

    [Fact]
    public void The_palette_shows_the_shortcut_in_effect()
    {
        using var t = new TestApp();
        ((CommandRegistry)t.App.Commands).ApplyShortcuts(Overrides((CommandIds.FileSave, "Ctrl+Alt+Comma"), (CommandIds.FileOpen, "none")));
        var palette = new CommandPaletteViewModel(t.App.Commands);
        Assert.Equal("Ctrl+Alt+,", palette.Items.Single(i => i.Id == CommandIds.FileSave).GestureText);
        Assert.Equal(string.Empty, palette.Items.Single(i => i.Id == CommandIds.FileOpen).GestureText);
    }
}
