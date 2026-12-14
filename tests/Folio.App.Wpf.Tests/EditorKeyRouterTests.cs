using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The key routing of ADR 0136 as a table: which <c>AcceleratorKeyPressed</c> events of an editor page the shell takes.
/// Pure logic, no window. Real keys never reach these tests: whether WebView2 raises the event for each key, and the
/// modifier state it is raised with, are checked by the owner with a real keyboard.
/// </summary>
public sealed class EditorKeyRouterTests
{
    private const int VkMenu = 0x12, VkF = 0x46, VkV = 0x56, VkQ = 0x51, VkE = 0x45, VkUp = 0x26, VkLeft = 0x25;
    private const int VkF3 = 0x72, VkH = 0x48;
    private const int VkF4 = 0x73, VkF10 = 0x79, VkSpace = 0x20, VkEscape = 0x1B, VkP = 0x50, VkZ = 0x5A, VkD1 = 0x31;

    private static readonly ShellKeyMap Map = ShellKeyMap.Create(['F', 'V', 'W'], ["Ctrl+Shift+P", "Ctrl+Alt+S", "Alt+F4"]);

    private readonly EditorKeyRouter _router = new();

    private static AcceleratorKey Down(int vk, bool alt = false, bool ctrl = false, bool shift = false, bool win = false, bool repeat = false, long pointer = 0) =>
        new(alt && !ctrl || vk == VkF10 ? CoreWebView2KeyEventKind.SystemKeyDown : CoreWebView2KeyEventKind.KeyDown, vk, repeat, alt, ctrl, shift, win, pointer);

    private static AcceleratorKey Up(int vk, bool alt = false, bool ctrl = false, bool shift = false, long pointer = 0) =>
        new(alt && !ctrl || vk is VkMenu or VkF10 ? CoreWebView2KeyEventKind.SystemKeyUp : CoreWebView2KeyEventKind.KeyUp, vk, false, alt, ctrl, shift, false, pointer);

    private KeyDecision Route(AcceleratorKey key, ShellKeyMap? map = null) => _router.Route(key, map ?? Map);

    [Fact]
    public void Alt_plus_a_menu_access_key_opens_that_menu_and_its_repeat_and_release_are_swallowed()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true)));
        Assert.Equal(new KeyDecision(KeyRoute.ShellAccessKey, 'F'), Route(Down(VkF, alt: true)));
        Assert.Equal(KeyRoute.Swallow, Route(Down(VkF, alt: true, repeat: true)).Route);
        Assert.Equal(KeyRoute.Swallow, Route(Up(VkF, alt: true)).Route);
        // Alt was part of a chord: its release is not a lone Alt.
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu)));
        // The F key is the page's again afterwards.
        Assert.Equal(KeyDecision.Page, Route(Up(VkF)));
    }

    [Fact]
    public void A_taken_key_whose_release_went_to_the_menu_is_the_pages_again_on_its_next_press()
    {
        // After Alt+F the menu has the keyboard, so the F release never reaches the page's router.
        Assert.Equal(KeyRoute.ShellAccessKey, Route(Down(VkF, alt: true)).Route);
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, ctrl: true))); // Ctrl+F, later, back in the editor: Monaco's find
        Assert.Equal(KeyDecision.Page, Route(Up(VkF, ctrl: true)));

        Assert.Equal(KeyRoute.ShellActivateMenu, Route(Down(VkF10)).Route);
        Assert.Equal(KeyRoute.ShellActivateMenu, Route(Down(VkF10)).Route); // F10 again after the menu took the release
    }

    [Fact]
    public void The_find_keys_reach_the_page_which_forwards_them_as_commands_with_their_region()
    {
        // folio-6ov, ADR 0824: the shell's router never takes Ctrl+F, Ctrl+H, F3 or Shift+F3; the page's forwarding table does,
        // so the command knows whether the editor or the preview had the keyboard. Alt+E (the new Edit menu) is a menu key.
        ShellKeyMap map = ShellKeyMap.Create(['F', 'E', 'V', 'W'], ["Ctrl+Shift+P", "Ctrl+F", "Ctrl+H", "F3", "Shift+F3"]);
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, ctrl: true), map));
        Assert.Equal(KeyDecision.Page, Route(Up(VkF, ctrl: true), map));
        Assert.Equal(KeyDecision.Page, Route(Down(VkH, ctrl: true), map));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF3), map));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF3, shift: true), map));
        Assert.Equal(new KeyDecision(KeyRoute.ShellAccessKey, 'E'), Route(Down(VkE, alt: true), map));
    }

    [Fact]
    public void Each_menu_access_key_maps_to_its_own_menu()
    {
        Assert.Equal(new KeyDecision(KeyRoute.ShellAccessKey, 'V'), Route(Down(VkV, alt: true)));
        Assert.Equal(KeyRoute.Swallow, Route(Up(VkV, alt: true)).Route);
        Assert.Equal(new KeyDecision(KeyRoute.ShellAccessKey, 'W'), Route(Down(0x57, alt: true)));
    }

    [Theory]
    [InlineData(VkE)] // no Edit menu
    [InlineData(VkZ)]
    [InlineData(VkD1)]
    public void Alt_plus_a_key_that_is_no_menu_access_key_stays_with_the_page(int vk)
    {
        Assert.Equal(KeyDecision.Page, Route(Down(vk, alt: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(vk, alt: true)));
    }

    [Theory]
    [InlineData(VkUp)] // Monaco: move line up
    [InlineData(VkLeft)] // Monaco: cursor back / navigate
    [InlineData(VkF4)] // Alt+F4 closes the window through the browser's default handling (owner check passes today)
    [InlineData(VkSpace)] // system menu
    [InlineData(0x72)] // Alt+F3 and other function keys
    public void Monaco_and_system_alt_chords_stay_with_the_page(int vk)
    {
        Assert.Equal(KeyDecision.Page, Route(Down(vk, alt: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(vk, alt: true)));
    }

    [Fact]
    public void Alt_shift_plus_an_access_key_stays_with_the_page()
    {
        // Monaco binds Alt+Shift chords (Alt+Shift+F format document, Alt+Shift+A block comment, Alt+Shift+I cursors).
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, alt: true, shift: true)));
    }

    [Theory]
    [InlineData(VkQ)] // AltGr+Q is @ on German keyboards
    [InlineData(VkE)] // AltGr+E is the euro sign
    [InlineData(VkF)] // AltGr+F types a character on some layouts; never the File menu
    [InlineData(0x53)] // Ctrl+Alt+S: Save All, forwarded by the page (ADR 0123)
    public void AltGr_and_ctrl_alt_chords_stay_with_the_page_so_they_type_or_are_forwarded(int vk)
    {
        // Windows reports AltGr as Ctrl+Alt; Ctrl+Alt key messages are WM_KEYDOWN, not WM_SYSKEYDOWN.
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true, ctrl: true)));
        Assert.Equal(KeyDecision.Page, Route(Down(vk, alt: true, ctrl: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(vk, alt: true, ctrl: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu, ctrl: true)));
    }

    [Fact]
    public void AltGr_pressed_and_released_alone_does_not_activate_the_menu()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true, ctrl: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu, ctrl: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu)));
    }

    [Fact]
    public void A_lone_alt_press_and_release_activates_the_menu_bar_on_release()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true)));
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true, repeat: true))); // held a while
        Assert.Equal(new KeyDecision(KeyRoute.ShellActivateMenu), Route(Up(VkMenu)));
        // A second release without a press is not another activation.
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu)));
    }

    [Fact]
    public void Alt_with_another_key_in_between_does_not_activate_the_menu_bar()
    {
        Route(Down(VkMenu, alt: true));
        Assert.Equal(KeyDecision.Page, Route(Down(VkUp, alt: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(VkUp, alt: true)));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu)));
    }

    [Fact]
    public void Alt_click_in_the_page_does_not_activate_the_menu_bar()
    {
        // Monaco adds a cursor on Alt+click; the click shows up as a changed pointer-down count.
        Route(Down(VkMenu, alt: true, pointer: 4));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu, pointer: 5)));
    }

    [Fact]
    public void Shift_alt_does_not_activate_the_menu_bar()
    {
        // Alt+Shift switches the input language on Windows.
        Route(Down(VkMenu, alt: true, shift: true));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu, shift: true)));
    }

    [Fact]
    public void F10_activates_the_menu_bar_and_shift_F10_stays_with_the_page()
    {
        Assert.Equal(new KeyDecision(KeyRoute.ShellActivateMenu), Route(Down(VkF10)));
        Assert.Equal(KeyRoute.Swallow, Route(Down(VkF10, repeat: true)).Route);
        Assert.Equal(KeyRoute.Swallow, Route(Up(VkF10)).Route);
        Assert.Equal(KeyDecision.Page, Route(Down(VkF10, shift: true))); // context menu
        Assert.Equal(KeyDecision.Page, Route(Down(VkF10, ctrl: true)));
    }

    [Fact]
    public void F10_bound_to_a_command_stays_with_the_page_which_forwards_it()
    {
        ShellKeyMap map = ShellKeyMap.Create(['F'], ["F10"]);
        Assert.False(map.F10ActivatesMenu);
        Assert.Equal(KeyDecision.Page, Route(Down(VkF10), map));
    }

    [Fact]
    public void Forwarded_shell_chords_and_editing_keys_stay_with_the_page_so_commands_never_fire_twice()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkP, ctrl: true, shift: true))); // Ctrl+Shift+P, forwarded by the page
        Assert.Equal(KeyDecision.Page, Route(Down(VkEscape)));
        Assert.Equal(KeyDecision.Page, Route(Down(0x09))); // Tab
        Assert.Equal(KeyDecision.Page, Route(Down(0x0D))); // Enter
        Assert.Equal(KeyDecision.Page, Route(Down(0xE5))); // VK_PROCESSKEY: IME composition
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, win: true, alt: true)));
    }

    [Fact]
    public void An_access_key_bound_to_a_command_stays_with_the_page()
    {
        // A command on Alt+F is forwarded by the page (ADR 0123); the File menu must not open as well.
        ShellKeyMap map = ShellKeyMap.Create(['F', 'V'], ["Alt+F"]);
        Assert.DoesNotContain('F', map.AccessKeys);
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, alt: true), map));
        Assert.Equal(new KeyDecision(KeyRoute.ShellAccessKey, 'V'), Route(Down(VkV, alt: true), map));
    }

    [Fact]
    public void Without_a_menu_every_key_goes_to_the_page()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkMenu, alt: true), ShellKeyMap.Empty));
        Assert.Equal(KeyDecision.Page, Route(Up(VkMenu), ShellKeyMap.Empty));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF, alt: true), ShellKeyMap.Empty));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF10), ShellKeyMap.Empty));
    }

    [Fact]
    public void Map_takes_letters_and_digits_case_insensitively_and_ignores_other_characters()
    {
        ShellKeyMap map = ShellKeyMap.Create(['f', '1', '&', 'é'], []);
        Assert.Equal(['1', 'F'], map.AccessKeys.Order());
        Assert.True(map.MenuKeys);
        Assert.True(map.F10ActivatesMenu);
    }

    [Theory]
    [InlineData("_File", 'F')]
    [InlineData("Re_vert File", 'v')]
    [InlineData("A__b_c", 'c')]
    [InlineData("No key", null)]
    [InlineData("trailing_", null)]
    public void Access_key_of_a_menu_header(string header, char? expected) =>
        Assert.Equal(expected, EditorKeyboard.AccessKeyOf(header));

    // ---- F6 / Shift+F6 (ADR 0821): WebView2 takes them as Focus Next/Previous Pane in windowed hosting -----------------

    private const int VkF6 = 0x75, VkShift = 0x10;

    private static readonly ShellKeyMap PaneMap = ShellKeyMap.Create(
        ['F'],
        ["F6", "Shift+F6"],
        ShellKeyMap.PaneCommandsOf([("window.focusNextRegion", "F6"), ("window.focusPreviousRegion", "Shift+F6"), ("view.find", "Ctrl+F")]));

    [Fact]
    public void F6_and_Shift_F6_run_their_commands_in_the_shell_and_their_repeat_and_release_are_swallowed()
    {
        Assert.Equal(new KeyDecision(KeyRoute.ShellCommand, CommandId: "window.focusNextRegion"), Route(Down(VkF6), PaneMap));
        Assert.Equal(KeyRoute.Swallow, Route(Down(VkF6, repeat: true), PaneMap).Route);
        Assert.Equal(KeyRoute.Swallow, Route(Up(VkF6), PaneMap).Route);

        Assert.Equal(KeyDecision.Page, Route(Down(VkShift, shift: true), PaneMap));
        Assert.Equal(new KeyDecision(KeyRoute.ShellCommand, CommandId: "window.focusPreviousRegion"), Route(Down(VkF6, shift: true), PaneMap));
        Assert.Equal(KeyRoute.Swallow, Route(Up(VkF6, shift: true), PaneMap).Route);
        Assert.True(Route(Down(VkF6), PaneMap).Handled); // a fresh press after the release is taken again
    }

    [Fact]
    public void F6_chords_with_ctrl_or_alt_and_unbound_F6_stay_with_the_page()
    {
        Assert.Equal(KeyDecision.Page, Route(Down(VkF6, ctrl: true), PaneMap));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF6, alt: true), PaneMap));
        Assert.Equal(KeyDecision.Page, Route(Down(VkF6))); // Map binds nothing to F6
        Assert.Equal(KeyDecision.Page, Route(Down(VkF6), ShellKeyMap.Empty));
    }

    [Fact]
    public void Only_F6_and_Shift_F6_count_as_pane_commands()
    {
        IReadOnlyDictionary<string, string> pane = ShellKeyMap.PaneCommandsOf([("a", "F6"), ("b", "F6"), ("c", "Ctrl+F6"), ("d", null), ("e", "Shift+F6")]);
        Assert.Equal(new Dictionary<string, string> { ["F6"] = "a", ["Shift+F6"] = "e" }, pane);
    }
}