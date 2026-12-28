using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.App.Wpf.Interop;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// ADR 0904 (folio-1eob): keys that something else than WPF's message loop takes from the queue and throws away come back, in order. Windows
/// itself does that only with real key presses, which a test must not send on the owner's computer. So here the test takes them away, from
/// a window nobody sees. The real keys are typed in KeyboardFollowsTabTests, on the CI runner.
/// </summary>
public sealed class DroppedKeysTests
{
    private const int KeyDown = 0x0100;
    private const int KeyUp = 0x0101;
    private const int Char = 0x0102;
    private const int Enter = 0x0D;
    private const int Finished = NativeMethods.WmApp + 0x52;

    [Fact]
    public void Keys_that_were_thrown_away_come_back_in_front_of_the_next_one()
    {
        string got = Typed(window =>
        {
            Press(window, 'A', 'B', 'C');
            ThrowAwayKeys();
            Press(window, 'D');
        });
        Assert.Equal("abcd", got);
    }

    [Fact]
    public void They_come_back_when_nothing_is_typed_after_them()
    {
        string got = Typed(window =>
        {
            Press(window, 'A', 'B');
            ThrowAwayKeys();
        });
        Assert.Equal("ab", got);
    }

    [Fact]
    public void Enter_comes_back_as_a_key()
    {
        string got = Typed(window =>
        {
            Press(window, 'A', Enter, 'B');
            ThrowAwayKeys();
        });
        Assert.Equal("a<Enter>b", got);
    }

    [Fact]
    public void A_character_that_was_on_its_way_keeps_its_place()
    {
        string got = Typed(window =>
        {
            NativeMethods.PostMessage(window, KeyDown, 'A', 0);
            ThrowAwayKeys();
            NativeMethods.PostMessage(window, Char, 'x', 0);
            Press(window, 'B');
        });
        Assert.Equal("xab", got);
    }

    [Fact]
    public void Shift_counts_as_it_was_when_the_key_was_pressed()
    {
        string got = Typed(window =>
        {
            var shift = new byte[256];
            shift[0x10] = 0x80;
            SetKeyboardState(shift);
            Press(window, 'A');
            ThrowAwayKeys();
            SetKeyboardState(new byte[256]);
            Press(window, 'B');
        });
        Assert.Equal("Ab", got);
    }

    [Fact]
    public void A_shortcut_does_not_come_back()
    {
        string got = Typed(window =>
        {
            var control = new byte[256];
            control[0x11] = 0x80;
            SetKeyboardState(control);
            Press(window, 'V');
            ThrowAwayKeys();
            SetKeyboardState(new byte[256]);
            Press(window, 'B');
        });
        Assert.Equal("b", got);
    }

    /// <summary>WPF ignores a character behind a key that did something, until the next key: so a key nobody has stands in between.</summary>
    [Fact]
    public void A_letter_behind_Enter_has_a_key_in_front_of_it()
    {
        string got = Typed(window =>
        {
            Press(window, Enter, 'B', 'C');
            ThrowAwayKeys();
        }, noKey: "|");
        Assert.Equal("<Enter>|bc", got);
    }

    [Fact]
    public void Keys_that_were_not_thrown_away_are_entered_once()
    {
        string got = Typed(window => Press(window, 'A', 'B', 'C'));
        Assert.Equal("abc", got);
    }

    [Fact]
    public void Nothing_comes_back_once_the_box_has_lost_the_keyboard()
    {
        string got = Typed(window =>
        {
            Press(window, 'A');
            ThrowAwayKeys();
        }, watched: false);
        Assert.Equal(string.Empty, got);
    }

    /// <summary>What a window gets: characters, and Enter as a key. <paramref name="type"/> runs on the window's thread, between two messages.</summary>
    private static string Typed(Action<nint> type, bool watched = true, string noKey = "")
    {
        string got = string.Empty;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new HwndSource(new HwndSourceParameters("DroppedKeys test") { ParentWindow = NativeMethods.HwndMessage, WindowStyle = 0 });
                DroppedKeys? watch = null;
                window.AddHook((nint _, int message, nint wParam, nint _, ref bool handled) =>
                {
                    handled = message is KeyDown or KeyUp or Char or Finished;
                    if (message == Char && !char.IsControl((char)wParam)) got += (char)wParam;
                    if (message == KeyDown && wParam == Enter) got += "<Enter>";
                    if (message == KeyDown && wParam == 0xE8) got += noKey;
                    if (message == Finished) Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.ApplicationIdle);
                    return 0;
                });
                window.Dispatcher.BeginInvoke(() =>
                {
                    Assert.True(SetKeyboardState(new byte[256])); // no Shift or Caps Lock, for this thread only
                    watch = new DroppedKeys();
                    if (!watched) watch.Dispose();
                    type(window.Handle);
                    // Behind the keys that are still in the queue, and once more behind those that came back.
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => NativeMethods.PostMessage(window.Handle, Finished, 0, 0));
                });
                Dispatcher.Run();
                watch?.Dispose();
            }
            catch (Exception e)
            {
                failure = e;
            }
        }) { IsBackground = true, Name = "DroppedKeys test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The thread did not end.");
        Assert.Null(failure);
        return got;
    }

    private static void Press(nint window, params int[] keys)
    {
        foreach (int key in keys)
        {
            Assert.True(NativeMethods.PostMessage(window, KeyDown, key, 1));
            Assert.True(NativeMethods.PostMessage(window, KeyUp, key, unchecked((nint)0xC0000001)));
        }
    }

    /// <summary>As the wait for a lock does it with real keys: takes them from the queue and does nothing with them.</summary>
    private static void ThrowAwayKeys()
    {
        while (PeekMessage(out _, 0, KeyDown, KeyUp, 1)) { }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKeyboardState(byte[] state);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out MSG message, nint window, uint first, uint last, uint remove);
}
