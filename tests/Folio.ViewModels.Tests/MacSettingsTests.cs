using System.Globalization;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Settings;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>What the settings window has on a Mac, in words that fit there (ADR 0891). Runs on every platform.</summary>
public sealed class MacSettingsTests : IDisposable
{
    private static readonly SettingsContents Mac = SettingsCatalog.For(ShortcutPlatform.Mac);

    private readonly TestApp _t = new(ShortcutPlatform.Mac);
    private readonly SettingsHarness _settings = new();
    private readonly FakeSettingsPresenter _presenter = new();

    public MacSettingsTests() => _t.App.AttachSettings(_settings.Store, _presenter);

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
    }

    private SettingsViewModel Open()
    {
        _t.App.ShowSettings();
        return _presenter.Shown[^1];
    }

    [Fact]
    public void Every_row_of_the_Mac_exists_and_no_page_or_group_is_empty()
    {
        Assert.Equal(SettingsCatalog.MacIds.Order(StringComparer.Ordinal), Mac.Rows.Select(r => r.Id).Order(StringComparer.Ordinal));
        Assert.Equal(["Appearance", "Files", "Editor", "Preview", "Privacy and security", "Print and PDF", "Connections", "Keyboard", "About"], Mac.Pages.Select(p => p.Title));
        Assert.All(Mac.Pages, p => Assert.Contains(Mac.Rows, r => r.PageId == p.Id));
        Assert.All(Mac.Groups, g => Assert.Contains(Mac.Rows, r => r.GroupId == g.Id));
        Assert.All(Mac.Rows, r => Assert.Contains(Mac.Groups, g => g.Id == r.GroupId));
    }

    [Fact]
    public void The_window_of_Windows_is_the_whole_catalogue()
    {
        SettingsContents windows = SettingsCatalog.For(ShortcutPlatform.Windows);
        Assert.Same(SettingsCatalog.Rows, windows.Rows);
        Assert.Same(SettingsCatalog.Pages, windows.Pages);
        Assert.Same(SettingsCatalog.Groups, windows.Groups);
    }

    [Fact]
    public void The_words_name_nothing_the_Mac_does_not_have()
    {
        string[] foreign = ["Windows", "Explorer", "Ctrl", "Quick Open", "F8", "Uninstall", "registry", "\\"];
        SettingsViewModel vm = Open();
        string[] words =
        [
            .. Mac.Pages.Select(p => p.Title), .. Mac.Groups.Select(g => g.Heading), .. vm.AllRows.SelectMany(r => new[] { r.Label, r.HelpText, r.TagText ?? string.Empty }),
            SettingsCatalog.ChangeMarksExplanation, .. ListWords(vm.LinkSites), .. ListWords(vm.ExcludedFolders), .. ListWords(vm.UserHistoryExclusions),
        ];
        Assert.All(words, w => Assert.All(foreign, f => Assert.DoesNotContain(f, w, StringComparison.OrdinalIgnoreCase)));

        static string[] ListWords(StringListEditorViewModel list)
        {
            foreach (StringListRowViewModel row in list.Rows.ToArray()) row.RemoveCommand.Execute(null);
            return [list.Summary, list.ListName, list.NewName, list.NewHelp, list.AddName, list.EntryHelp];
        }
    }

    /// <summary>On Windows its row needs an installed Folio. Notifications of macOS need none (ADR 0903).</summary>
    [Fact]
    public void Inbox_notifications_can_be_turned_on_in_every_copy()
    {
        SettingRowViewModel row = Open().AllRows.Single(r => r.Id == "connections.inboxToasts");
        Assert.True(row.IsAvailable);
        Assert.False(_settings.Store.Current.Connections.InboxToasts);
    }

    [Fact]
    public void Search_finds_only_what_the_Mac_has()
    {
        SettingsViewModel vm = Open();
        vm.SearchText = "wrap";
        Assert.Equal(["editor.wordWrap"], vm.AllRows.Where(r => r.IsVisible).Select(r => r.Id));
        vm.SearchText = "registry";
        Assert.True(vm.HasNoResults);
    }

    [Fact]
    public async Task Resetting_a_page_leaves_settings_the_window_does_not_show()
    {
        _settings.Store.Update(s => s with { Theme = ThemeMode.Dark, Display = s.Display with { FollowWindowsTextSize = !s.Display.FollowWindowsTextSize } });
        bool follows = _settings.Store.Current.Display.FollowWindowsTextSize;
        SettingsViewModel vm = Open();
        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await vm.ResetPageCommand.ExecuteAsync(null);
        Assert.Equal(ThemeMode.System, _settings.Store.Current.Theme);
        Assert.Equal(follows, _settings.Store.Current.Display.FollowWindowsTextSize);
    }

    [Fact]
    public void The_keyboard_page_lists_what_the_shell_offers_and_still_sees_the_other_commands()
    {
        string[] offered = [CommandIds.FileSave, CommandIds.FileOpen];
        _t.App.OffersCommand = offered.Contains;
        ShortcutEditorViewModel editor = Open().Shortcuts!;
        Assert.Equal(offered.Order(StringComparer.Ordinal), editor.Rows.Select(r => r.Id).Order(StringComparer.Ordinal));
        Assert.StartsWith("2 commands", editor.Summary, StringComparison.Ordinal);

        editor.SelectedRow = editor.Rows.Single(r => r.Id == CommandIds.FileSave);
        editor.ChangeCommand.Execute(null);
        Assert.True(_t.App.Commands.TryGet(CommandIds.FilePrint, out FolioCommand? print));
        editor.Record(print!.Shortcut);
        Assert.True(editor.IsAsking); // Print is not listed, but its key is taken
        Assert.Contains(print.DisplayName, editor.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0x01, "s", true, false, false, false, "Ctrl+S")]
    [InlineData(0x01, "S", true, false, true, false, "Ctrl+Shift+S")]
    [InlineData(0x06, "y", true, false, false, false, "Ctrl+Y")] // a German keyboard: Y is where Z is on an American one
    [InlineData(0x07, "ч", true, false, false, false, "Ctrl+X")] // a Russian one types no Latin letter
    [InlineData(0x12, "&", true, true, false, false, "Ctrl+Alt+1")] // a French one
    [InlineData(0x2B, ",", true, false, false, false, "Ctrl+Comma")]
    [InlineData(0x7B, null, true, false, false, true, "Ctrl+Win+Left")]
    [InlineData(0x30, "\t", false, false, false, true, "Win+Tab")]
    [InlineData(0x64, null, false, false, true, false, "Shift+F8")]
    [InlineData(0x35, "\u001b", false, false, false, false, "Escape")]
    public void A_key_press_becomes_a_gesture(int code, string? typed, bool command, bool option, bool shift, bool control, string expected)
    {
        string? gesture = MacKeyPress.ToGesture(code, typed, command, option, shift, control);
        Assert.Equal(expected, gesture);
    }

    [Fact]
    public void Every_key_with_a_name_makes_a_valid_gesture()
    {
        string[] gestures = [.. Enumerable.Range(0, 128).Select(code => MacKeyPress.ToGesture(code, null, true, true, true, true)).OfType<string>()];
        Assert.All(gestures, g => Assert.True(Gesture.IsValid(g), g));
        Assert.Equal(gestures.Length, gestures.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("Ctrl+Alt+Shift+Win+Backquote", gestures);
    }

    [Theory]
    [InlineData(0x52)] // 0 on the number pad
    [InlineData(0x39)] // Caps Lock
    [InlineData(0x0A)] // the extra key of European keyboards
    public void A_key_without_a_name_is_not_a_gesture(int code) => Assert.Null(MacKeyPress.ToGesture(code, "x", true, false, false, false));

    [Theory]
    [InlineData("100%", true, "110%")]
    [InlineData("100", false, "90%")]
    [InlineData("500%", true, "500%")]
    [InlineData("104 %", true, "110%")]
    [InlineData("big", true, null)]
    public void The_buttons_beside_the_zoom_go_through_its_steps(string text, bool larger, string? expected) =>
        Assert.Equal(expected, NumberSteps.NextZoom(text, larger));

    [Theory]
    [InlineData("30", 0.5, "30.5")]
    [InlineData(" 1 ", -0.5, "0.5")]
    [InlineData("600", 0.5, "600")]
    [InlineData("0.1", -5, "0.25")]
    [InlineData("0.3", 0.1, "0.4")]
    [InlineData("many", 1, null)]
    [InlineData("", 1, null)]
    [InlineData("NaN", 1, null)]
    public void The_buttons_beside_a_number_step_within_its_range(string text, double step, string? expected)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, NumberSteps.Next(text, step, 0.25, 600));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
