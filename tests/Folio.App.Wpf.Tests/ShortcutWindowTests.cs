using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Input;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Settings;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shell follows a changed shortcut (folio-cb6, ADR 0866): key bindings, menus, tooltips and the keys of the isolated views, and
/// the settings window records one. Real windows on the test UI thread, off-screen and never activated; key events are raised, not sent.
/// </summary>
public sealed class ShortcutWindowTests(WpfUiThread ui) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private static ShortcutOverrides Overrides(params (string Id, string Value)[] items) => ShortcutOverrides.From(items.Select(i => new ShortcutOverride(i.Id, i.Value)));

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(c => Descendants<T>(c).Concat(c is T t ? [t] : []));

    private Task WithWindowsAsync(int count, Action<AppViewModel, MainWindow[]> test) => ui.RunAsync(() =>
    {
        Directory.CreateDirectory(_dir);
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        PanelLayoutTests.EnsureApplicationResources();
        MainWindow[] windows = [.. Enumerable.Range(0, count).Select(_ => TestWindows.MakeNonActivating(new MainWindow(app, app.NewWindow(), NullLogger.Instance)))];
        try
        {
            test(app, windows);
        }
        finally
        {
            foreach (MainWindow window in windows)
            {
                window.CloseFromViewModel();
            }
        }

        return Task.CompletedTask;
    });

    private static (string Id, string Gesture)[] Bindings(MainWindow window) =>
        [.. window.InputBindings.OfType<KeyBinding>().Where(b => b.Command is FolioCommand).Select(b => (((FolioCommand)b.Command).Id, ((KeyGesture)b.Gesture).DisplayString)).Order()];

    [Fact]
    public Task Key_bindings_follow_every_change_in_every_window_without_leftovers() => WithWindowsAsync(2, (app, windows) =>
    {
        var commands = (CommandRegistry)app.Commands;
        int others = windows[0].InputBindings.Count - Bindings(windows[0]).Length;
        foreach (ShortcutOverrides change in new[]
                 {
                     Overrides((CommandIds.FileSave, "Ctrl+Alt+K")),
                     Overrides((CommandIds.FileSave, "Ctrl+O"), (CommandIds.FileOpen, "none")),
                     Overrides((CommandIds.FileSave, "none")),
                     ShortcutOverrides.Empty,
                 })
        {
            commands.ApplyShortcuts(change);
            (string, string)[] expected = [.. app.Commands.Commands.Where(c => c.Shortcut is not null).Select(c => (c.Id, c.Shortcut!)).Order()];
            foreach (MainWindow window in windows)
            {
                Assert.Equal(expected, Bindings(window));
                Assert.Equal(expected.Length + others, window.InputBindings.Count);
            }
        }
    });

    [Fact]
    public Task Menus_and_tooltips_name_the_shortcut_in_effect() => WithWindowsAsync(1, (app, windows) =>
    {
        MainWindow window = windows[0];
        MenuItem save = Descendants<MenuItem>(window).Single(m => m.Tag as string == CommandIds.FileSave);
        MenuItem undo = Descendants<MenuItem>(window).Single(m => m.Tag as string == CommandIds.EditUndo);
        var raw = Descendants<System.Windows.Controls.Primitives.ButtonBase>(window.ViewToolbar).First(b => b.Tag as string == CommandIds.ViewRaw);
        Assert.Equal(("Ctrl+S", "Ctrl+S"), (save.InputGestureText, AutomationProperties.GetAcceleratorKey(save)));
        Assert.Equal("Close tab (Ctrl+W, middle click)", window.FindResource("CloseTabToolTip"));

        ((CommandRegistry)app.Commands).ApplyShortcuts(Overrides(
            (CommandIds.FileSave, "Ctrl+Alt+Comma"), (CommandIds.ViewRaw, "none"), (CommandIds.FileClose, "none"), (CommandIds.FileNew, "Ctrl+J"), (CommandIds.FileOpen, "none"),
            (CommandIds.ViewZoomReset, "Ctrl+Alt+0"), (CommandIds.SearchReplaceInFiles, "none"), (CommandIds.SearchFindNext, "F9")));

        Assert.Equal(("Ctrl+Alt+,", "Ctrl+Alt+Comma"), (save.InputGestureText, AutomationProperties.GetAcceleratorKey(save)));
        Assert.Equal("Ctrl+Z", undo.InputGestureText);
        Assert.Equal(("Raw View", ""), (raw.ToolTip, AutomationProperties.GetAcceleratorKey(raw)));
        Assert.Equal("Close tab (middle click)", window.FindResource("CloseTabToolTip"));
        Assert.Equal("Reset zoom (Ctrl+Alt+0)", window.StatusZoomButton.ToolTip);
        Assert.Equal("Show Replace", window.FindResource("ShowReplaceToolTip"));
        Assert.Equal("Next match (F9, Enter)", window.FindResource("FindNextToolTip"));
        Assert.StartsWith("New file: Ctrl+J     Open file: File > Open     ", (string)window.FindResource("EmptyWindowHint"), StringComparison.Ordinal);
    });

    [Fact]
    public Task A_closed_window_no_longer_follows() => WithWindowsAsync(1, (app, windows) =>
    {
        windows[0].CloseFromViewModel();
        (string, string)[] before = Bindings(windows[0]);
        ((CommandRegistry)app.Commands).ApplyShortcuts(Overrides((CommandIds.FileSave, "none")));
        Assert.Equal(before, Bindings(windows[0]));
    });

    [Fact]
    public Task The_menu_keys_the_rules_warn_about_are_the_menu_s() => WithWindowsAsync(1, (_, windows) =>
    {
        IEnumerable<char> keys = windows[0].MainMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).Select(h => char.ToUpperInvariant(h[h.IndexOf('_', StringComparison.Ordinal) + 1]));
        Assert.Equal(keys.Order(), ShortcutPolicy.MenuAccessKeys.Order());
    });

    [Fact]
    public void The_keys_of_the_isolated_views_follow_and_zoom_s_other_keys_go_with_the_default()
    {
        using var t = new TestAppViewModel();
        var keys = new HtmlViewKeys(t.App.Commands.Commands);
        static AcceleratorKey Down(int vk) => new(CoreWebView2KeyEventKind.KeyDown, vk, IsRepeat: false, Alt: false, Ctrl: true, Shift: false, Win: false);
        Assert.Equal(CommandIds.ViewZoomReset, keys.Route(Down(0x60)).CommandId);

        ((CommandRegistry)t.App.Commands).ApplyShortcuts(Overrides((CommandIds.FileSave, "Ctrl+J"), (CommandIds.ViewZoomReset, "Ctrl+Alt+0")));
        keys.Update(t.App.Commands.Commands);

        Assert.Null(keys.CommandFor(Key.S, ModifierKeys.Control));
        Assert.Equal(CommandIds.FileSave, keys.Route(Down(0x4A)).CommandId);
        Assert.False(keys.Route(Down(0x60)).Handled);
        Assert.Equal(CommandIds.ViewZoomIn, keys.Route(Down(0x6B)).CommandId);
    }

    [Fact]
    public void Every_key_that_can_be_chosen_is_recorded_as_the_gesture_that_binds_it()
    {
        ModifierKeys[] modifiers =
        [
            ModifierKeys.None, ModifierKeys.Control, ModifierKeys.Alt, ModifierKeys.Shift, ModifierKeys.Control | ModifierKeys.Alt, ModifierKeys.Control | ModifierKeys.Shift,
            ModifierKeys.Alt | ModifierKeys.Shift, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift,
        ];
        int allowed = 0;
        foreach (Key key in Enum.GetValues<Key>().Distinct())
        {
            foreach (ModifierKeys m in modifiers)
            {
                if (KeyGestures.FromKey(key, m) is not { } gesture || ShortcutPolicy.Check(gesture, []).IsRefused)
                {
                    continue;
                }

                KeyGesture bound = KeyGestures.TryCreate(gesture)!;
                Assert.Equal((key, m), (bound.Key, bound.Modifiers));
                allowed++;
            }
        }

        Assert.True(allowed > 200, $"{allowed}");
        Assert.Null(KeyGestures.FromKey(Key.LeftCtrl, ModifierKeys.Control));
        Assert.Null(KeyGestures.FromKey(Key.NumPad0, ModifierKeys.Control));
    }

    [Fact]
    public Task The_settings_window_records_a_key_and_Escape_only_cancels() => ui.RunAsync(() =>
    {
        PanelLayoutTests.EnsureApplicationResources();
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "settings"), _ => null, _ => Path.Combine(_dir, "settings"));
        using var store = new SettingsStore(paths);
        using var t = new TestAppViewModel();
        var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs(), services: new SettingsWindowServices { Commands = t.App.Commands });
        model.ShowPage("keyboard");
        SettingsWindow window = TestWindows.MakeNonActivating(new SettingsWindow(model));
        window.Show();
        try
        {
            window.UpdateLayout();
            ShortcutEditorViewModel editor = model.Shortcuts!;
            editor.SelectedRow = editor.Rows.Single(r => r.Id == CommandIds.FileSave);

            editor.ChangeCommand.Execute(null);
            Press(window, Key.Escape);
            Assert.False(editor.IsBusy);
            Assert.True(window.IsVisible, "Escape cancelled the recording, not the window");

            editor.ChangeCommand.Execute(null);
            Press(window, Key.LeftCtrl);
            Assert.True(editor.IsRecording);
            Assert.Empty(editor.ErrorText);
            Press(window, Key.Tab);
            Assert.NotEmpty(editor.ErrorText);
            Press(window, Key.F9);
            Assert.False(editor.IsBusy);
            Assert.Equal("F9", store.Current.Keyboard.Shortcuts.Find(CommandIds.FileSave)!.Value.Value);
        }
        finally
        {
            window.Close();
        }

        return Task.CompletedTask;

        static void Press(Window target, Key key)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(e);
            Assert.True(e.Handled);
        }
    });

    [Fact]
    public void Only_a_gesture_with_Ctrl_and_Alt_is_asked_what_it_types()
    {
        Assert.Null(KeyboardLayoutText.CharacterTypedBy("Ctrl+S"));
        Assert.Null(KeyboardLayoutText.CharacterTypedBy("Ctrl+Alt+F9")); // on every layout; what letters type depends on this PC's
    }
}
