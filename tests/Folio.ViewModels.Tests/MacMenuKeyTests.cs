using Folio.ViewModels.Commands;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Shortcuts as the menu bar of Folio for Mac takes them.</summary>
public sealed class MacMenuKeyTests
{
    [Theory]
    [InlineData("Ctrl+S", "s", true, false, false, false)]
    [InlineData("Ctrl+Shift+S", "s", true, true, false, false)]
    [InlineData("Ctrl+Alt+F", "f", true, false, true, false)]
    [InlineData("Win+Tab", "\t", false, false, false, true)]
    [InlineData("Ctrl+Plus", "+", true, false, false, false)]
    [InlineData("Ctrl+Minus", "-", true, false, false, false)]
    [InlineData("Ctrl+0", "0", true, false, false, false)]
    [InlineData("Ctrl+Backslash", "\\", true, false, false, false)]
    public void A_shortcut_becomes_a_character_with_its_modifier_keys(
        string gesture, string character, bool command, bool shift, bool option, bool control) =>
        Assert.Equal(new MacMenuKey(character, MacSpecialKey.None, command, shift, option, control), MacMenuKey.FromGesture(gesture));

    [Theory]
    [InlineData("Ctrl+Alt+Left", MacSpecialKey.Left)]
    [InlineData("Ctrl+Alt+Right", MacSpecialKey.Right)]
    [InlineData("Ctrl+Alt+Up", MacSpecialKey.Up)]
    [InlineData("Ctrl+Alt+Down", MacSpecialKey.Down)]
    public void An_arrow_key_is_named(string gesture, MacSpecialKey key) =>
        Assert.Equal(new MacMenuKey(string.Empty, key, Command: true, Shift: false, Option: true, Control: false), MacMenuKey.FromGesture(gesture));

    [Theory]
    [InlineData("F3", MacSpecialKey.F3, false)]
    [InlineData("F6", MacSpecialKey.F6, false)]
    [InlineData("Shift+F6", MacSpecialKey.F6, true)]
    [InlineData("Shift+F10", MacSpecialKey.F10, true)]
    public void A_function_key_is_named(string gesture, MacSpecialKey key, bool shift) =>
        Assert.Equal(new MacMenuKey(string.Empty, key, Command: false, shift, Option: false, Control: false), MacMenuKey.FromGesture(gesture));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("not a shortcut")]
    [InlineData("Home")]
    [InlineData("Shift+PageDown")]
    public void What_a_menu_cannot_show_has_no_menu_key(string? gesture) => Assert.Null(MacMenuKey.FromGesture(gesture));

    [Fact]
    public void Commands_with_different_Mac_shortcuts_have_different_menu_keys()
    {
        using var t = new TestApp(ShortcutPlatform.Mac);
        MacMenuKey[] keys = [.. t.App.Commands.Commands.Select(c => MacMenuKey.FromGesture(c.ShownShortcut)).OfType<MacMenuKey>()];

        Assert.NotEmpty(keys);
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }
}
