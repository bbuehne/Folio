using System.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Display;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Content zoom of a tab, the zoom commands and the interface scale (folio-4x5.16, ADR 0734).</summary>
public sealed class ContentZoomTests
{
    /// <summary>A tab view state as the editor page leaves it: the Monaco blob with the page's zoom, no zoom blob.</summary>
    private static TabViewState PageState(double zoom)
    {
        var caret = new Folio.Core.Bridge.Protocol.Position { Line = 1, Column = 1 };
        var state = new Folio.Core.Bridge.Protocol.EditorViewState
        {
            Cursor = caret,
            Selections = [new Folio.Core.Bridge.Protocol.Selection { Anchor = caret, Active = caret }],
            FirstVisibleLine = 1,
            ScrollTop = 0,
            Zoom = zoom,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        };
        return EditorViewStates.ToTabViewState(state, TabViewState.Empty);
    }

    private static DocumentTabViewModel NewTab() =>
        new(TextDocument.Create("# a\n", DocumentEncoding.Utf8, LineEnding.Lf), new FakeDialogs(), untitledNumber: 1);

    // ---- the tab ----

    [Fact]
    public void A_new_tab_follows_the_setting_until_it_is_zoomed()
    {
        DocumentTabViewModel tab = NewTab();
        Assert.Null(tab.ContentZoom);
        Assert.Equal(1.0, tab.EffectiveZoom);
        Assert.False(tab.IsZoomed);

        tab.DefaultZoom = 1.25;
        Assert.Null(tab.ContentZoom);
        Assert.Equal(1.25, tab.EffectiveZoom);
        Assert.True(tab.IsZoomed);
        Assert.Equal("125%", tab.ZoomDisplay);
    }

    [Fact]
    public void Zoom_in_and_out_take_the_preset_steps_and_reset_returns_to_the_setting()
    {
        DocumentTabViewModel tab = NewTab();
        tab.DefaultZoom = 1.25;
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tab.ZoomIn();
        Assert.Equal(1.5, tab.ContentZoom);
        Assert.Equal(1.5, tab.EffectiveZoom);
        Assert.Contains(nameof(DocumentTabViewModel.EffectiveZoom), changed);
        Assert.Contains(nameof(DocumentTabViewModel.ViewState), changed); // saved with the session

        tab.ZoomOut();
        tab.ZoomOut();
        Assert.Equal(1.1, tab.ContentZoom);

        tab.ResetZoom();
        Assert.Null(tab.ContentZoom);
        Assert.Equal(1.25, tab.EffectiveZoom);
    }

    [Fact]
    public void Zooming_to_the_setting_value_makes_the_tab_follow_the_setting_again()
    {
        DocumentTabViewModel tab = NewTab();
        tab.ZoomIn(); // 110%
        tab.ZoomOut(); // back to 100%, which is the setting
        Assert.Null(tab.ContentZoom);
        Assert.False(tab.ViewState.Blobs.ContainsKey(EditorViewStates.ZoomBlob));

        tab.DefaultZoom = 2;
        Assert.Equal(2, tab.EffectiveZoom); // follows the new setting
    }

    [Fact]
    public void A_tab_with_its_own_zoom_keeps_it_when_the_setting_changes()
    {
        DocumentTabViewModel tab = NewTab();
        tab.SetContentZoom(1.75);
        int effectiveChanges = 0;
        tab.PropertyChanged += (_, e) => effectiveChanges += e.PropertyName == nameof(DocumentTabViewModel.EffectiveZoom) ? 1 : 0;

        tab.DefaultZoom = 1.5;
        Assert.Equal(1.75, tab.EffectiveZoom);
        Assert.Equal(0, effectiveChanges);

        tab.DefaultZoom = 1.75; // the setting reaches the tab's zoom: from now on it follows the setting
        Assert.Null(tab.ContentZoom);
        Assert.Equal(1.75, tab.EffectiveZoom);
        Assert.Equal(0, effectiveChanges);
    }

    [Fact]
    public void The_zoom_is_clamped_to_the_supported_range()
    {
        DocumentTabViewModel tab = NewTab();
        tab.SetContentZoom(9);
        Assert.Equal(5, tab.EffectiveZoom);
        tab.ZoomIn();
        Assert.Equal(5, tab.EffectiveZoom);
        tab.SetContentZoom(0.01);
        Assert.Equal(0.25, tab.EffectiveZoom);
        tab.ZoomOut();
        Assert.Equal(0.25, tab.EffectiveZoom);
    }

    [Fact]
    public void The_tab_zoom_is_kept_in_the_view_state_blob_and_read_back()
    {
        DocumentTabViewModel tab = NewTab();
        tab.SetContentZoom(2.5);
        Assert.Equal("2.5", tab.ViewState.Blobs[EditorViewStates.ZoomBlob]);

        DocumentTabViewModel restored = NewTab();
        restored.ViewState = tab.ViewState;
        Assert.Equal(2.5, restored.ContentZoom);
        Assert.Equal(2.5, restored.EffectiveZoom);
    }

    [Fact]
    public void Other_blobs_survive_a_zoom_change()
    {
        DocumentTabViewModel tab = NewTab();
        tab.ViewState = new TabViewState
        {
            CaretLine = 3,
            Blobs = new Dictionary<string, string> { [EditorViewStates.MonacoBlob] = "{}", ["preview"] = "x" },
        };
        tab.SetContentZoom(1.5);
        tab.ResetZoom();
        Assert.Equal(3, tab.ViewState.CaretLine);
        Assert.Equal("{}", tab.ViewState.Blobs[EditorViewStates.MonacoBlob]);
        Assert.Equal("x", tab.ViewState.Blobs["preview"]);
        Assert.False(tab.ViewState.Blobs.ContainsKey(EditorViewStates.ZoomBlob));
    }

    [Fact]
    public void A_session_saved_before_the_zoom_blob_takes_the_page_zoom_when_it_differs_from_the_setting()
    {
        TabViewState older = PageState(1.5);
        Assert.False(older.Blobs.ContainsKey(EditorViewStates.ZoomBlob));

        DocumentTabViewModel zoomed = NewTab();
        zoomed.ViewState = older;
        zoomed.AdoptPageZoomFromOlderSession();
        Assert.Equal(1.5, zoomed.ContentZoom);

        DocumentTabViewModel atSetting = NewTab();
        atSetting.DefaultZoom = 1.5;
        atSetting.ViewState = older;
        atSetting.AdoptPageZoomFromOlderSession();
        Assert.Null(atSetting.ContentZoom); // the page showed the setting: the tab keeps following it

        DocumentTabViewModel newer = NewTab();
        newer.ViewState = EditorViewStates.WithContentZoom(PageState(1.5), 2);
        newer.AdoptPageZoomFromOlderSession();
        Assert.Equal(2, newer.ContentZoom); // the blob wins over the page zoom
    }

    [Fact]
    public void A_bad_zoom_blob_is_ignored()
    {
        var state = new TabViewState { Blobs = new Dictionary<string, string> { [EditorViewStates.ZoomBlob] = "huge" } };
        Assert.Null(EditorViewStates.ContentZoomOf(state));
        state = new TabViewState { Blobs = new Dictionary<string, string> { [EditorViewStates.ZoomBlob] = "NaN" } };
        Assert.Null(EditorViewStates.ContentZoomOf(state));
    }

    [Fact]
    public void Same_editor_state_sees_a_zoom_change()
    {
        TabViewState a = PageState(1);
        TabViewState b = EditorViewStates.WithContentZoom(a, 2);
        Assert.False(EditorViewStates.SameEditorState(a, b));
        Assert.True(EditorViewStates.SameEditorState(b, EditorViewStates.WithContentZoom(a, 2)));
    }

    // ---- commands ----

    [Fact]
    public async Task Zoom_commands_are_registered_with_their_gestures_and_act_on_the_active_tab()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.ViewZoomIn, out FolioCommand? zoomIn));
        Assert.True(t.App.Commands.TryGet(CommandIds.ViewZoomOut, out FolioCommand? zoomOut));
        Assert.True(t.App.Commands.TryGet(CommandIds.ViewZoomReset, out FolioCommand? reset));
        Assert.Equal("Ctrl+Plus", zoomIn!.DefaultGesture);
        Assert.Equal("Ctrl+Minus", zoomOut!.DefaultGesture);
        Assert.Equal("Ctrl+0", reset!.DefaultGesture);
        Assert.False(zoomIn.IsEnabled); // no tab

        // The editor page forwards the chords to these commands (ADR 0123).
        Assert.Equal("Ctrl+Equal", EditorShortcuts.ToChord(zoomIn.DefaultGesture!));
        Assert.Equal("Ctrl+Minus", EditorShortcuts.ToChord(zoomOut.DefaultGesture!));
        Assert.Equal("Ctrl+Digit0", EditorShortcuts.ToChord(reset.DefaultGesture!));

        await t.App.Commands.ExecuteAsync(CommandIds.FileNew, null, Ct);
        DocumentTabViewModel tab = Assert.Single(Assert.Single(t.App.Windows).Tabs);
        Assert.True(zoomIn.IsEnabled);

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewZoomIn, null, Ct));
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.ViewZoomIn, null, Ct));
        Assert.Equal(1.25, tab.EffectiveZoom);
        await t.App.Commands.ExecuteAsync(CommandIds.ViewZoomOut, null, Ct);
        Assert.Equal(1.1, tab.EffectiveZoom);
        await t.App.Commands.ExecuteAsync(CommandIds.ViewZoomReset, null, Ct);
        Assert.Equal(1.0, tab.EffectiveZoom);
        Assert.Null(tab.ContentZoom);
    }

    [Fact]
    public async Task Tabs_take_the_zoom_setting_when_added_and_when_it_changes()
    {
        using var t = new TestApp();
        using var settings = new SettingsHarness("""{ "editor": { "zoom": 1.5 } }""");
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter());

        await t.App.Commands.ExecuteAsync(CommandIds.FileNew, null, Ct);
        await t.App.Commands.ExecuteAsync(CommandIds.FileNew, null, Ct);
        DocumentTabViewModel[] tabs = [.. Assert.Single(t.App.Windows).Tabs];
        Assert.All(tabs, tab => Assert.Equal(1.5, tab.EffectiveZoom));
        tabs[1].SetContentZoom(3);

        Assert.True(settings.Store.Update(s => s with { Editor = s.Editor with { Zoom = 2 } }).Success);
        await SettingsHarness.WaitUntilAsync(() => tabs[0].EffectiveZoom == 2, "the follower tab to take the new setting");
        Assert.Equal(2, tabs[0].DefaultZoom);
        Assert.Equal(2, tabs[1].DefaultZoom);
        Assert.Equal(3, tabs[1].EffectiveZoom); // zoomed on its own: keeps its zoom
    }

    // ---- the editor host context ----

    [Fact]
    public void The_page_settings_carry_the_zoom_setting_and_the_interface_scale()
    {
        FolioSettings settings = FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { Zoom = 1.25 } };
        Folio.Core.Bridge.Protocol.EditorSettings wire = EditorHostContext.MapSettings(settings, 1.75);
        Assert.Equal(1.25, wire.DefaultZoom);
        Assert.Equal(1.75, wire.InterfaceScale);

        var context = new EditorHostContext(
            new Folio.Core.Bridge.Protocol.ThemeInfo { Mode = Folio.Core.Bridge.Protocol.ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false },
            settings, new CommandRegistry(), "en-US");
        Assert.Equal(1.0, context.Settings.InterfaceScale);
        int raised = 0;
        context.SettingsChanged += (_, _) => raised++;
        context.UpdateInterfaceScale(1.5);
        Assert.Equal(1.5, context.Settings.InterfaceScale);
        Assert.Equal(1, raised);
        context.UpdateInterfaceScale(1.5);
        Assert.Equal(1, raised); // unchanged: no settings.changed
        context.UpdateSettings(settings with { Editor = settings.Editor with { WordWrap = false } });
        Assert.Equal(1.5, context.Settings.InterfaceScale); // a settings change keeps the interface scale
        Assert.Throws<ArgumentOutOfRangeException>(() => context.UpdateInterfaceScale(0));
    }

    // ---- interface scale ----

    [Fact]
    public async Task Display_scale_multiplies_the_setting_by_the_windows_text_size_and_follows_both()
    {
        using var settings = new SettingsHarness("""{ "display": { "interfaceScale": 1.5 } }""");
        var windows = new FakeTextScale { Factor = 1.25 };
        using var display = new DisplayScale(settings.Store, windows);
        int changes = 0;
        display.Changed += (_, _) => Interlocked.Increment(ref changes);
        Assert.Equal(1.875, display.InterfaceScale);
        Assert.Equal(1.25, display.WindowsTextScale);

        windows.Set(2.25); // 1.5 x 2.25 = 3.375: capped
        Assert.Equal(ZoomLevels.MaxEffectiveInterfaceScale, display.InterfaceScale);
        Assert.Equal(1, changes);

        Assert.True(settings.Store.Update(s => s with { Display = s.Display with { FollowWindowsTextSize = false } }).Success);
        await SettingsHarness.WaitUntilAsync(() => display.InterfaceScale == 1.5, "the scale to drop the Windows text size");
        Assert.Equal(2.25, display.WindowsTextScale);

        windows.Set(1.0); // not followed: the scale stays, the reported text size changes
        Assert.Equal(1.5, display.InterfaceScale);
        Assert.Equal(1.0, display.WindowsTextScale);

        Assert.True(settings.Store.Update(s => s with { Editor = s.Editor with { WordWrap = false } }).Success);
        int before = Volatile.Read(ref changes);
        await Task.Delay(50, Ct);
        Assert.Equal(before, Volatile.Read(ref changes)); // other settings do not touch the scale
    }

    [Fact]
    public void Display_scale_treats_a_bad_windows_value_as_no_text_scaling()
    {
        using var settings = new SettingsHarness();
        using var display = new DisplayScale(settings.Store, new FakeTextScale { Factor = double.NaN });
        Assert.Equal(1.0, display.InterfaceScale);
        using var small = new DisplayScale(settings.Store, new FakeTextScale { Factor = 0.5 });
        Assert.Equal(1.0, small.WindowsTextScale);
    }

    [Fact]
    public void Settings_window_edits_the_interface_size_and_shows_what_is_in_effect()
    {
        using var settings = new SettingsHarness();
        var windows = new FakeTextScale { Factor = 1.25 };
        using var display = new DisplayScale(settings.Store, windows);
        using var vm = new SettingsViewModel(settings.Store, new FakeDispatcher(), new FakeDialogs(), display: display);

        Assert.Equal(1.0, vm.InterfaceScale);
        Assert.True(vm.FollowWindowsTextSize);
        Assert.Equal(["100%", "125%", "150%", "175%", "200%"], vm.InterfaceScaleChoices.Select(c => c.Label));
        Assert.Equal("Windows text size 125%: Folio's interface is drawn at 125%.", vm.InterfaceScaleSummary);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.InterfaceScale = 1.75;
        Assert.Equal(1.75, settings.Store.Current.Display.InterfaceScale);
        Assert.Contains("\"interfaceScale\": 1.75", settings.ReadFile()!, StringComparison.Ordinal);
        Assert.Equal("Windows text size 125%: Folio's interface is drawn at 219%.", vm.InterfaceScaleSummary);

        vm.FollowWindowsTextSize = false;
        Assert.False(settings.Store.Current.Display.FollowWindowsTextSize);
        Assert.Equal("Windows text size 125% (not followed): Folio's interface is drawn at 175%.", vm.InterfaceScaleSummary);

        changed.Clear();
        windows.Set(1.5);
        Assert.Contains(nameof(SettingsViewModel.InterfaceScaleSummary), changed);
        Assert.Equal("Windows text size 150% (not followed): Folio's interface is drawn at 175%.", vm.InterfaceScaleSummary);

        vm.FollowWindowsTextSize = true;
        vm.InterfaceScale = 2;
        Assert.Equal("Windows text size 150%: Folio's interface is drawn at 300%.", vm.InterfaceScaleSummary); // exactly the cap
        windows.Set(2);
        Assert.Equal("Windows text size 200%: Folio's interface is drawn at 300% (the largest size).", vm.InterfaceScaleSummary);
    }

    [Fact]
    public void A_hand_edited_interface_size_between_the_steps_is_listed()
    {
        using var settings = new SettingsHarness("""{ "display": { "interfaceScale": 1.1 } }""");
        using var vm = new SettingsViewModel(settings.Store, new FakeDispatcher(), new FakeDialogs());
        Assert.Equal(["100%", "110%", "125%", "150%", "175%", "200%"], vm.InterfaceScaleChoices.Select(c => c.Label));
        Assert.Equal(1.1, vm.InterfaceScale);
        Assert.Equal("Folio's interface is drawn at 110%.", vm.InterfaceScaleSummary);
    }

    [Fact]
    public void The_settings_window_keeps_the_content_zoom_field()
    {
        using var settings = new SettingsHarness();
        using var vm = new SettingsViewModel(settings.Store, new FakeDispatcher(), new FakeDialogs());
        vm.ZoomPercentText = "175";
        Assert.Null(vm.ZoomPercentError);
        Assert.Equal(1.75, settings.Store.Current.Editor.Zoom);
    }

    private sealed class FakeTextScale : IWindowsTextScale
    {
        public double Factor { get; set; } = 1.0;

        public event EventHandler? Changed;

        public void Set(double factor)
        {
            Factor = factor;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
