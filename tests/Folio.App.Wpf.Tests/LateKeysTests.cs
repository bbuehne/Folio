using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// ADR 0910 (folio-6220): keys that reach the shell's window after its box lost the keyboard to a page. For a window nobody sees, with
/// posted messages; the real keys are typed in KeyboardFollowsTabTests, on the CI runner.
/// </summary>
public sealed class LateKeysTests
{
    private const int KeyDown = 0x0100;
    private const int Char = 0x0102;
    private const int Enter = 0x0D;
    private const int Left = 0x25;

    [Fact]
    public void A_character_on_its_way_when_the_box_lost_the_keyboard_is_collected()
    {
        (string late, string window) = Typed(shellHasKeyboard: false, Char, 'a');
        Assert.Equal("a", late);
        Assert.Equal(string.Empty, window);
    }

    [Fact]
    public void A_key_that_was_still_in_the_queue_is_collected_once()
    {
        (string late, string window) = Typed(shellHasKeyboard: false, KeyDown, 'A', KeyDown, 'B', KeyDown, Enter, KeyDown, 'C');
        Assert.Equal("ab\nc", late);
        Assert.Equal(string.Empty, window); // neither the keys nor characters made from them
    }

    [Theory]
    [InlineData('\r')]
    [InlineData('\b')]
    [InlineData('\t')]
    public void The_character_of_a_key_the_box_has_acted_on_does_not_count_again(char character)
    {
        (string late, _) = Typed(shellHasKeyboard: false, Char, character);
        Assert.Equal(string.Empty, late);
    }

    [Fact]
    public void A_key_that_types_nothing_goes_on()
    {
        (string late, string window) = Typed(shellHasKeyboard: false, KeyDown, Left);
        Assert.Equal(string.Empty, late);
        Assert.Equal("<37>", window);
    }

    [Fact]
    public void Once_something_of_the_shell_has_the_keyboard_the_keys_are_its_own()
    {
        (string late, string window) = Typed(shellHasKeyboard: true, KeyDown, 'A');
        Assert.Equal(string.Empty, late);
        Assert.Equal("<65>a", window);
    }

    /// <summary>What was collected, and what the window got after all, for pairs of a message and its key or character.</summary>
    private static (string Late, string Window) Typed(bool shellHasKeyboard, params int[] messages)
    {
        string late = string.Empty, got = string.Empty;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new HwndSource(new HwndSourceParameters("LateKeys test") { ParentWindow = NativeMethods.HwndMessage, WindowStyle = 0 });
                window.AddHook((nint _, int message, nint wParam, nint _, ref bool handled) =>
                {
                    handled = message is KeyDown or Char;
                    if (message == Char) got += (char)wParam;
                    if (message == KeyDown) got += $"<{wParam}>";
                    return 0;
                });
                window.Dispatcher.BeginInvoke(() =>
                {
                    Assert.True(SetKeyboardState(new byte[256])); // no Shift or Caps Lock, for this thread only
                    var keys = new LateKeys(window.Handle, () => shellHasKeyboard, text => late += text);
                    for (int i = 0; i < messages.Length; i += 2) Assert.True(NativeMethods.PostMessage(window.Handle, messages[i], messages[i + 1], 1));
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                    {
                        keys.Dispose();
                        Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.ApplicationIdle);
                    });
                });
                Dispatcher.Run();
            }
            catch (Exception e)
            {
                failure = e;
            }
        }) { IsBackground = true, Name = "LateKeys test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The thread did not end.");
        Assert.Null(failure);
        return (late, got);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKeyboardState(byte[] state);
}
