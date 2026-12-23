using System.Windows.Input;
using Folio.App.Wpf.Input;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.WebHost;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Xunit;
using PageThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using SettingsThemeMode = Folio.Core.Settings.ThemeMode;

namespace Folio.App.Wpf.Tests;

public sealed class ShellLogicTests
{
    [Theory]
    [InlineData("Ctrl+S", Key.S, ModifierKeys.Control)]
    [InlineData("Ctrl+Shift+S", Key.S, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData("Ctrl+Alt+S", Key.S, ModifierKeys.Control | ModifierKeys.Alt)]
    [InlineData("Ctrl+Shift+PageUp", Key.PageUp, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData("Ctrl+Shift+PageDown", Key.PageDown, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData("Ctrl+Tab", Key.Tab, ModifierKeys.Control)]
    [InlineData("Alt+F4", Key.F4, ModifierKeys.Alt)]
    [InlineData("F5", Key.F5, ModifierKeys.None)]
    [InlineData("Ctrl+1", Key.D1, ModifierKeys.Control)]
    [InlineData("Ctrl+Win+Comma", Key.OemComma, ModifierKeys.Control | ModifierKeys.Windows)]
    public void Registry_gestures_translate_to_WPF_key_gestures(string text, Key key, ModifierKeys modifiers)
    {
        KeyGesture? gesture = KeyGestures.TryCreate(text);

        Assert.NotNull(gesture);
        Assert.Equal(key, gesture.Key);
        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(text, gesture.DisplayString);
    }

    [Fact]
    public void A_bare_letter_cannot_be_a_WPF_key_binding_and_a_malformed_gesture_throws()
    {
        Assert.Null(KeyGestures.TryCreate("A"));
        Assert.Throws<ArgumentException>(() => KeyGestures.TryCreate("Shift+Ctrl+S"));
    }

    [Fact]
    public void Every_registered_default_gesture_becomes_a_key_binding_for_its_command()
    {
        using var t = new TestAppViewModel();
        var unsupported = new List<FolioCommand>();
        FolioCommand[] withGesture = [.. t.App.Commands.Commands.Where(c => c.DefaultGesture is not null)];

        IReadOnlyList<KeyBinding> bindings = KeyGestures.CreateKeyBindings(t.App.Commands.Commands, unsupported.Add);

        Assert.Empty(unsupported);
        Assert.Equal(withGesture.Length, bindings.Count);
        KeyBinding moveLeft = Assert.Single(bindings, b => ((FolioCommand)b.Command).Id == CommandIds.TabMoveLeft);
        var gesture = (KeyGesture)moveLeft.Gesture;
        Assert.Equal(Key.PageUp, gesture.Key);
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, gesture.Modifiers);
        Assert.Contains(bindings, b => ((FolioCommand)b.Command).Id == CommandIds.FileSave && ((KeyGesture)b.Gesture).Key == Key.S);
    }

    [Fact]
    public void File_dialog_filters_use_the_win32_pattern_syntax()
    {
        Assert.Equal(
            "Markdown (*.md;*.markdown)|*.md;*.markdown|All files (*.*)|*.*",
            DialogService.BuildFilter([new FileTypeFilter("Markdown", ["md", "markdown"]), new FileTypeFilter("All files", ["*"])]));
        Assert.Equal("All files (*.*)|*.*", DialogService.BuildFilter([]));
    }

    [Theory]
    [InlineData(SettingsThemeMode.Light, false, ThemeVariant.Light)]
    [InlineData(SettingsThemeMode.Dark, true, ThemeVariant.Dark)]
    [InlineData(SettingsThemeMode.System, true, ThemeVariant.Light)]
    [InlineData(SettingsThemeMode.System, false, ThemeVariant.Dark)]
    public void The_theme_setting_overrides_Windows_and_system_follows_it(SettingsThemeMode setting, bool windowsLight, ThemeVariant expected)
    {
        Assert.Equal(expected, ThemeService.Resolve(setting, windowsLight));
    }

    [Theory]
    [InlineData(ThemeVariant.Light, false, true, PageThemeMode.Light)]
    [InlineData(ThemeVariant.Dark, false, true, PageThemeMode.Dark)] // no contrast theme: the window colour says nothing
    [InlineData(ThemeVariant.Light, true, false, PageThemeMode.HighContrast)]
    [InlineData(ThemeVariant.Dark, true, true, PageThemeMode.HighContrastLight)]
    public void A_contrast_theme_wins_and_is_light_or_dark_by_its_own_background(ThemeVariant variant, bool on, bool light, PageThemeMode expected)
    {
        Assert.Equal(expected, EditorHostService.ModeFor(variant, on, light));
    }

    [Fact]
    public void Windows_contrast_theme_is_read_as_WPF_reads_it()
    {
        // Read only: the machine's own setting, whatever it is, asked for in two ways.
        Assert.Equal(System.Windows.SystemParameters.HighContrast, WindowsContrast.IsOn);
        System.Windows.Media.Color window = System.Windows.SystemColors.WindowColor;
        Assert.Equal(Folio.Core.Theming.ContrastTheme.IsLightBackground(window.R, window.G, window.B), WindowsContrast.HasLightBackground);
    }

    [Fact]
    public void A_change_of_Windows_look_is_announced_even_when_light_or_dark_stays()
    {
        using var env = new Infrastructure.TestEnvironment();
        using var settings = new Folio.Core.Settings.SettingsStore(env.Paths);
        using var theme = new ThemeService(settings, new InlineDispatcher(), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        int looks = 0, variants = 0;
        theme.SystemAppearanceChanged += (_, _) => looks++;
        theme.Changed += (_, _) => variants++;

        theme.OnSystemAppearanceChanged(); // a contrast theme or another accent colour: the pages must hear of it (ADR 0879)

        Assert.Equal((1, 0), (looks, variants));
    }
}
