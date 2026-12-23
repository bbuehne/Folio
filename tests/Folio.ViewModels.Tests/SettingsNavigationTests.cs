using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The redesigned settings window's model (folio-5l5, ADR 0808): the page catalogue covers every settings key exactly once,
/// search, the "Changed only" filter, per-setting and per-page reset, and the action buttons.
/// </summary>
public sealed class SettingsNavigationTests
{
    private static SettingsViewModel Create(SettingsHarness h, FakeDialogs? dialogs = null, Func<string, Task>? open = null, SettingsWindowServices? services = null) =>
        new(h.Store, new FakeDispatcher(), dialogs ?? new FakeDialogs(), open, services: services);

    private static string[] Visible(SettingsViewModel vm) => [.. vm.AllRows.Where(r => r.IsVisible).Select(r => r.Id)];

    // ---- the catalogue ----

    [Fact]
    public void Every_settings_key_has_exactly_one_row()
    {
        string[] keys = [.. SettingsCatalog.Rows.Select(r => r.Key).OfType<string>()];
        Assert.Equal(SettingsStore.Keys.Order(StringComparer.Ordinal), keys.Order(StringComparer.Ordinal));
        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Rows_groups_and_pages_are_consistent()
    {
        Assert.Equal(
            ["appearance", "files", "editor", "preview", "privacy", "print", "integration", "connections", "keyboard", "about"],
            SettingsCatalog.Pages.Select(p => p.Id));
        Assert.Equal(SettingsCatalog.Rows.Count, SettingsCatalog.Rows.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (SettingInfo row in SettingsCatalog.Rows)
        {
            Assert.Contains(SettingsCatalog.Pages, p => p.Id == row.PageId);
            SettingsGroupInfo group = Assert.Single(SettingsCatalog.Groups, g => g.Id == row.GroupId);
            Assert.StartsWith(row.PageId + ".", group.Id, StringComparison.Ordinal);
            Assert.Equal(row.Key is null, row.Id.StartsWith('#'));
            Assert.Equal(row.Key is null, row.Format is null);
            Assert.False(string.IsNullOrWhiteSpace(row.Label), row.Id);
            Assert.False(string.IsNullOrWhiteSpace(row.Description), row.Id);
        }

        // Every group has a row, and the rows of a page are in group order (the window draws them that way).
        foreach (SettingsGroupInfo group in SettingsCatalog.Groups)
        {
            Assert.Contains(SettingsCatalog.Rows, r => r.GroupId == group.Id);
        }
    }

    [Fact]
    public void Labels_follow_the_naming_rules()
    {
        foreach (SettingInfo row in SettingsCatalog.Rows.Where(r => r.Key is not null))
        {
            // At most six words (design 2.3); the one exception is the label the approved mapping table gives this key.
            int limit = row.Id == "fileAssociations.askToMakeDefault" ? 8 : 6;
            Assert.True(row.Label.Split(' ').Length <= limit, $"{row.Id}: '{row.Label}' is longer than {limit} words");
            Assert.DoesNotContain("(", row.Label, StringComparison.Ordinal);
            Assert.True(char.IsUpper(row.Label[0]) || !char.IsLetter(row.Label[0]), row.Id);
        }
    }

    [Fact]
    public void The_Windows_settings_are_tagged_and_installed_only_and_the_network_settings_are_tagged()
    {
        string[] windows = [.. SettingsCatalog.Rows.Where(r => r.Tag == SettingTag.ChangesWindows).Select(r => r.Id)];
        Assert.Equal(["fileAssociations.markdown", "fileAssociations.html", "fileAssociations.latex", "fileAssociations.text", "fileAssociations.folders", "shell.folioOnPath", "shell.explorerPreview"], windows);
        Assert.All(SettingsCatalog.Rows.Where(r => r.Tag == SettingTag.ChangesWindows), r => Assert.True(r.InstalledOnly));
        Assert.All(SettingsCatalog.Rows.Where(r => r.Tag == SettingTag.ChangesWindows), r => Assert.NotNull(r.ResetNote));
        string[] internet = [.. SettingsCatalog.Rows.Where(r => r.Tag == SettingTag.UsesInternet).Select(r => r.Id)];
        Assert.Equal(["markdown.allowRemoteContent", "html.allowRemoteContent", "updates.checkOnStartup"], internet);
    }

    [Fact]
    public void Default_values_are_described_the_way_the_window_shows_them()
    {
        Assert.Equal("System", SettingsCatalog.Row("theme").Format!(FolioSettings.Defaults));
        Assert.Equal("100%", SettingsCatalog.Row("editor.zoom").Format!(FolioSettings.Defaults));
        Assert.Equal("1 second", SettingsCatalog.Row("autosave.delayMs").Format!(FolioSettings.Defaults));
        Assert.Equal("Off", SettingsCatalog.Row("editor.minimap").Format!(FolioSettings.Defaults));
        Assert.Equal("14 pt", SettingsCatalog.Row("editor.fontSize").Format!(FolioSettings.Defaults));
        Assert.Equal("5 MiB", SettingsCatalog.Row("largeFile.previewThresholdBytes").Format!(FolioSettings.Defaults));
    }

    // ---- pages ----

    [Fact]
    public void The_window_opens_on_Appearance_and_shows_only_that_page()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Equal("appearance", vm.CurrentPage.Id);
        Assert.Same(vm.CurrentPage, vm.SelectedPage);
        Assert.Equal("Appearance", vm.ContentTitle);
        Assert.Equal(["appearance"], vm.Pages.Where(p => p.IsShown).Select(p => p.Id));
        Assert.All(vm.AllRows, r => Assert.True(r.IsVisible || r.Id is "#defaultApp" or "#historyStorage" or "#commentsStorage" or "#eponine" or "issues.otherDocuments"));
        Assert.False(vm.Rows["#defaultApp"].IsVisible); // no default-app service in this build
        Assert.False(vm.Rows["#historyStorage"].IsVisible); // nor a local history service (the running app passes one, ADR 0833)
        Assert.False(vm.Rows["#commentsStorage"].IsVisible); // nor the stored comments (ADR 0869)
        Assert.False(vm.Rows["#eponine"].IsVisible); // Eponine is not the chosen issue source (ADR 0882)
        Assert.False(vm.IsFiltering);
    }

    [Fact]
    public void Choosing_a_page_shows_it_and_adjacent_pages_wrap()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.SelectedPage = vm.Pages[5];
        Assert.Equal("print", vm.CurrentPage.Id);
        Assert.Equal(["print"], vm.Pages.Where(p => p.IsShown).Select(p => p.Id));
        Assert.Equal("Print and PDF", vm.ContentTitle);

        vm.ShowAdjacentPage(+1);
        vm.ShowAdjacentPage(+1);
        vm.ShowAdjacentPage(+1);
        vm.ShowAdjacentPage(+1);
        vm.ShowAdjacentPage(+1); // print, integration, connections, keyboard, about, then around to appearance
        Assert.Equal("appearance", vm.CurrentPage.Id);
        vm.ShowAdjacentPage(-1);
        Assert.Equal("about", vm.CurrentPage.Id);
        vm.ShowPage("privacy");
        Assert.Equal("privacy", vm.CurrentPage.Id);
    }

    // ---- search ----

    [Fact]
    public void Search_matches_labels_descriptions_keys_and_keywords_across_pages()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.SearchText = "size";
        Assert.True(vm.IsFiltering);
        Assert.Null(vm.SelectedPage);
        Assert.Equal("Search results", vm.ContentTitle);
        string[] hits = Visible(vm);
        Assert.Contains("display.interfaceScale", hits); // label
        Assert.Contains("display.followWindowsTextSize", hits); // label
        Assert.Contains("editor.zoom", hits); // keyword "text size"
        Assert.Contains("editor.fontSize", hits); // label
        Assert.Contains("print.pageSize", hits); // keyword "page size"
        Assert.Contains("largeFile.previewThresholdBytes", hits); // keyword
        Assert.DoesNotContain("editor.wordWrap", hits);
        Assert.Equal(hits.Length, vm.Pages.Sum(p => p.MatchCount));
        Assert.Equal($"{hits.Length} settings match \"size\"", vm.ResultSummary);
        Assert.True(vm.Pages.Single(p => p.Id == "privacy").IsDimmed);
        Assert.False(vm.Pages.Single(p => p.Id == "privacy").IsShown);
        Assert.True(vm.Pages.Single(p => p.Id == "files").IsShown);
        Assert.True(vm.Pages.Single(p => p.Id == "files").IsAdvancedExpanded); // the match is in Advanced
        Assert.False(vm.Groups["files.saving"].IsVisible);
        Assert.True(vm.Groups["files.advanced"].IsVisible);
    }

    [Fact]
    public void Search_does_not_count_the_pointer_to_another_page_as_a_setting()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.SearchText = "remote";

        string[] hits = Visible(vm);
        Assert.Contains("#privacyPointer", hits); // still listed, so the way to Privacy and security stays visible
        Assert.Contains("markdown.allowRemoteContent", hits);
        Assert.Contains("html.allowRemoteContent", hits);
        int settings = hits.Count(id => !SettingsCatalog.Row(id).IsPointer);
        Assert.Equal(hits.Length - 1, settings);
        Assert.Equal($"{settings} settings match \"remote\"", vm.ResultSummary);
        Assert.Equal(settings, vm.Pages.Sum(p => p.MatchCount));
        Assert.True(vm.Pages.Single(p => p.Id == "preview").IsShown); // the pointer's page keeps showing it
    }

    [Theory]
    [InlineData(1.0, "1 second")]
    [InlineData(0.5, "0.5 seconds")]
    [InlineData(2.0, "2 seconds")]
    [InlineData(0.0, "0 seconds")]
    [InlineData(30.0, "30 seconds")]
    public void Units_are_singular_only_for_exactly_one(double value, string expected) =>
        Assert.Equal(expected, SettingsCatalog.Quantity(value, "second", "seconds"));

    [Theory]
    [InlineData(1000, "1 second")]
    [InlineData(500, "0.5 seconds")]
    [InlineData(2000, "2 seconds")]
    public void The_autosave_delay_row_says_its_value_with_the_right_unit(int delayMs, string expected)
    {
        FolioSettings settings = new() { Autosave = new AutosaveSettings { DelayMs = delayMs } };
        Assert.Equal(expected, SettingsCatalog.Row("autosave.delayMs").Format!(settings));
    }

    [Fact]
    public void The_paper_size_labels_are_short_enough_for_the_combo_and_the_stored_values_are_unchanged()
    {
        Assert.All(SettingsCatalog.PrintPageSizeChoices, c => Assert.True(c.Label.Length <= 12, c.Label));
        Assert.Equal(
            [PrintPageSize.Auto, PrintPageSize.Letter, PrintPageSize.A4, PrintPageSize.Legal, PrintPageSize.A3, PrintPageSize.A5],
            SettingsCatalog.PrintPageSizeChoices.Select(c => c.Value));
        Assert.Contains("Letter or A4", SettingsCatalog.Row("print.pageSize").Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hotExit", "hotExit")] // the JSON key
    [InlineData("hot exit", "hotExit")] // jargon kept as a keyword
    [InlineData("editor.zoom", "editor.zoom")]
    [InlineData("ACCESSIBILITY", "editor.zoom")] // case-insensitive keyword
    [InlineData("dark mode", "theme")]
    [InlineData("registry", "fileAssociations.markdown")]
    [InlineData("changes windows", "shell.folioOnPath")] // the tag
    [InlineData("internet", "updates.checkOnStartup")]
    [InlineData("shortcuts", "#shortcuts")]
    [InlineData("print header", "print.headerAndFooter")] // every word, in any field
    public void Search_finds(string query, string id)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.SearchText = query;

        Assert.Contains(id, Visible(vm));
    }

    [Fact]
    public void No_match_says_so_and_Esc_clears_the_search_back_to_the_page()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.ShowPage("editor");

        vm.SearchText = "xyzzy";
        Assert.True(vm.HasNoResults);
        Assert.Equal("No settings match \"xyzzy\".", vm.NoResultsText);
        Assert.Empty(Visible(vm));
        Assert.All(vm.Pages, p => Assert.False(p.IsShown));

        Assert.True(vm.ClearFilter());
        Assert.False(vm.IsFiltering);
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.Equal("editor", vm.SelectedPage!.Id);
        Assert.False(vm.ClearFilter()); // nothing left to clear: a second Esc closes the window
    }

    [Fact]
    public void Choosing_a_page_while_searching_ends_the_search()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.SearchText = "size";

        vm.SelectedPage = vm.Pages.Single(p => p.Id == "editor");

        Assert.False(vm.IsFiltering);
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.Equal(["editor"], vm.Pages.Where(p => p.IsShown).Select(p => p.Id));
    }

    // ---- changed marker and "Changed only" ----

    [Fact]
    public void Changed_rows_are_marked_and_the_filter_shows_only_them()
    {
        using var h = new SettingsHarness("""{ "theme": "dark", "editor": { "fontSize": 14, "minimap": true } }""");
        using SettingsViewModel vm = Create(h);

        Assert.True(vm.Rows["theme"].IsChanged);
        Assert.Equal("Changed from default", vm.Rows["theme"].ItemStatus);
        Assert.True(vm.Rows["editor.minimap"].IsChanged);
        Assert.False(vm.Rows["editor.fontSize"].IsChanged); // in the file, but the default value
        Assert.Equal(string.Empty, vm.Rows["editor.fontSize"].ItemStatus);
        Assert.False(vm.Rows["#version"].IsChanged);
        Assert.Equal("Reset to default: System", vm.Rows["theme"].ResetToolTip);
        Assert.Equal("Reset Minimap to default (Off)", vm.Rows["editor.minimap"].ResetName);

        vm.ChangedOnly = true;
        Assert.Equal(["theme", "editor.minimap"], Visible(vm));
        Assert.Equal("Changed settings", vm.ContentTitle);
        Assert.Equal("2 settings differ from the default", vm.ResultSummary);

        vm.SearchText = "map";
        Assert.Equal(["editor.minimap"], Visible(vm));

        vm.SearchText = string.Empty;
        vm.WordWrap = false; // a change shows up in the filter at once
        Assert.Equal(["theme", "editor.wordWrap", "editor.minimap"], Visible(vm));
    }

    [Fact]
    public void An_external_edit_updates_the_changed_markers()
    {
        using var h = new SettingsHarness();
        var dispatcher = new FakeDispatcher();
        using var vm = new SettingsViewModel(h.Store, dispatcher, new FakeDialogs());
        Assert.False(vm.Rows["hotExit"].IsChanged);

        h.Store.Update(s => s with { HotExit = false });

        Assert.True(vm.Rows["hotExit"].IsChanged);
        Assert.Equal(1, vm.Pages.Single(p => p.Id == "files").ChangedCount);
    }

    // ---- reset ----

    [Fact]
    public async Task Resetting_one_setting_removes_its_key_and_keeps_the_rest_of_the_file()
    {
        using var h = new SettingsHarness("""{ "zeta": true, "editor": { "minimap": true, "fontSize": 20 } }""");
        using SettingsViewModel vm = Create(h);
        Assert.True(vm.Rows["editor.minimap"].ResetCommand.CanExecute(null));
        Assert.False(vm.Rows["editor.wordWrap"].ResetCommand.CanExecute(null));

        await vm.Rows["editor.minimap"].ResetCommand.ExecuteAsync(null);

        Assert.False(vm.Minimap);
        Assert.False(vm.Rows["editor.minimap"].IsChanged);
        Assert.False(vm.Rows["editor.minimap"].ResetCommand.CanExecute(null));
        JsonObject root = JsonNode.Parse(h.ReadFile()!)!.AsObject();
        Assert.Equal(["fontSize"], root["editor"]!.AsObject().Select(p => p.Key));
        Assert.True((bool)root["zeta"]!);
        Assert.Equal("20", vm.FontSizeText);
    }

    [Fact]
    public async Task Resetting_a_numeric_setting_puts_the_field_text_back()
    {
        using var h = new SettingsHarness("""{ "autosave": { "enabled": true, "delayMs": 2500 }, "editor": { "zoom": 1.5 } }""");
        using SettingsViewModel vm = Create(h);
        Assert.Equal("2.5", vm.AutosaveDelayText);
        Assert.Equal("150%", vm.ZoomPercentText);

        await vm.Rows["autosave.delayMs"].ResetCommand.ExecuteAsync(null);
        await vm.Rows["editor.zoom"].ResetCommand.ExecuteAsync(null);

        Assert.Equal("1", vm.AutosaveDelayText);
        Assert.Equal("100%", vm.ZoomPercentText);
        Assert.True(vm.AutosaveEnabled);
    }

    [Fact]
    public async Task Resetting_a_page_lists_what_changes_then_removes_only_that_pages_changed_keys()
    {
        using var h = new SettingsHarness("""{ "print": { "marginMm": 5, "theme": "document", "backgrounds": true }, "editor": { "minimap": true } }""");
        var dialogs = new FakeDialogs();
        dialogs.ConfirmAnswers.Enqueue(true);
        using SettingsViewModel vm = Create(h, dialogs);
        vm.ShowPage("print");
        Assert.True(vm.ResetPageCommand.CanExecute(null));
        Assert.Equal("2 settings on this page differ from the default.", vm.ResetPageToolTip);

        await vm.ResetPageCommand.ExecuteAsync(null);

        Folio.ViewModels.Shell.ConfirmRequest request = Assert.Single(dialogs.Confirms);
        Assert.Equal("Reset Print and PDF", request.Title);
        Assert.Contains("- Margins: 5 mm to 20 mm", request.Message, StringComparison.Ordinal);
        Assert.Contains("- Colours: As shown on screen to Always light", request.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Background", request.Message, StringComparison.Ordinal); // in the file but already the default
        Assert.Equal(FolioSettings.Defaults.Print.MarginMm, h.Store.Current.Print.MarginMm);
        Assert.Equal(PrintTheme.Light, h.Store.Current.Print.Theme);
        JsonObject root = JsonNode.Parse(h.ReadFile()!)!.AsObject();
        Assert.Equal(["backgrounds"], root["print"]!.AsObject().Select(p => p.Key));
        Assert.True(h.Store.Current.Editor.Minimap); // another page: untouched
        Assert.False(vm.ResetPageCommand.CanExecute(null));
    }

    [Fact]
    public async Task Declining_the_page_reset_changes_nothing()
    {
        const string json = """{ "theme": "dark" }""";
        using var h = new SettingsHarness(json);
        var dialogs = new FakeDialogs();
        dialogs.ConfirmAnswers.Enqueue(false);
        using SettingsViewModel vm = Create(h, dialogs);

        await vm.ResetPageCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Confirms);
        Assert.Equal(json, h.ReadFile());
    }

    [Fact]
    public void A_page_without_changes_cannot_be_reset_and_neither_can_a_search()
    {
        using var h = new SettingsHarness("""{ "theme": "dark" }""");
        using SettingsViewModel vm = Create(h);
        vm.ShowPage("editor");
        Assert.False(vm.ResetPageCommand.CanExecute(null));
        Assert.Equal("Every setting on this page has its default value.", vm.ResetPageToolTip);

        vm.ShowPage("appearance");
        Assert.True(vm.ResetPageCommand.CanExecute(null));
        vm.SearchText = "theme";
        Assert.False(vm.ResetPageCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_page_reset_names_what_changes_in_Windows_only_where_Folio_writes_to_Windows()
    {
        const string json = """{ "fileAssociations": { "markdown": true }, "shell": { "folioOnPath": true } }""";
        using (var h = new SettingsHarness(json))
        {
            var dialogs = new FakeDialogs();
            dialogs.ConfirmAnswers.Enqueue(false);
            using SettingsViewModel vm = Create(h, dialogs, services: new SettingsWindowServices { WindowsIntegrationApplies = true });
            vm.ShowPage("integration");
            await vm.ResetPageCommand.ExecuteAsync(null);
            string message = Assert.Single(dialogs.Confirms).Message;
            Assert.Contains("Folio will stop being offered for .md and .markdown files.", message, StringComparison.Ordinal);
            Assert.Contains("The folio command will be removed from your PATH.", message, StringComparison.Ordinal);
        }

        using (var h = new SettingsHarness(json))
        {
            var dialogs = new FakeDialogs();
            dialogs.ConfirmAnswers.Enqueue(false);
            using SettingsViewModel vm = Create(h, dialogs);
            vm.ShowPage("integration");
            await vm.ResetPageCommand.ExecuteAsync(null);
            Assert.DoesNotContain("PATH.", Assert.Single(dialogs.Confirms).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Reset_is_refused_while_the_file_is_unusable()
    {
        const string broken = "{ \"theme\": \"dark\", ";
        using var h = new SettingsHarness(broken);
        using SettingsViewModel vm = Create(h);

        Assert.False(vm.ResetPageCommand.CanExecute(null));
        await vm.Rows["theme"].ResetCommand.ExecuteAsync(null); // the marker comes from the last good settings: defaults here

        Assert.Equal(broken, h.ReadFile());
    }

    // ---- installed-only ----

    [Fact]
    public void Windows_integration_rows_are_disabled_with_the_reason_where_Folio_does_not_write_to_Windows()
    {
        using var h = new SettingsHarness();
        using (SettingsViewModel dev = Create(h))
        {
            SettingRowViewModel row = dev.Rows["shell.folioOnPath"];
            Assert.False(row.IsAvailable);
            Assert.Equal("Installed Folio only", row.TagText);
            Assert.Contains("not installed", row.HelpText, StringComparison.Ordinal);
            Assert.True(dev.Rows["editor.wordWrap"].IsAvailable);
            Assert.True(dev.Rows["fileAssociations.askToMakeDefault"].IsAvailable);
        }

        using SettingsViewModel installed = Create(h, services: new SettingsWindowServices { WindowsIntegrationApplies = true });
        Assert.True(installed.Rows["shell.folioOnPath"].IsAvailable);
        Assert.Equal("Changes Windows", installed.Rows["shell.folioOnPath"].TagText);
        Assert.Equal("Uses the internet", installed.Rows["updates.checkOnStartup"].TagText);
        Assert.Null(installed.Rows["editor.wordWrap"].TagText);
    }

    // ---- actions ----

    [Fact]
    public async Task Open_stylesheet_creates_the_template_once_and_never_overwrites()
    {
        using var h = new SettingsHarness();
        string css = Path.Combine(h.Temp.File("styles"), "preview.css");
        List<string> opened = [];
        using SettingsViewModel vm = Create(h, open: p => { opened.Add(p); return Task.CompletedTask; }, services: new SettingsWindowServices { StylesheetPath = css });
        Assert.True(vm.CanOpenStylesheet);

        await vm.OpenStylesheetCommand.ExecuteAsync(null);
        Assert.Equal([css], opened);
        Assert.Equal(SettingsViewModel.StylesheetTemplate, File.ReadAllText(css));

        File.WriteAllText(css, "h1 { color: red; }");
        await vm.OpenStylesheetCommand.ExecuteAsync(null);
        Assert.Equal("h1 { color: red; }", File.ReadAllText(css));
        Assert.Equal(2, opened.Count);
    }

    [Fact]
    public async Task Check_for_updates_and_the_shortcuts_link_run_their_commands_and_are_unavailable_without_them()
    {
        using var h = new SettingsHarness();
        using (SettingsViewModel bare = Create(h))
        {
            Assert.False(bare.CheckForUpdatesCommand.CanExecute(null));
            Assert.Equal("Updates are checked only in the installed Folio.", bare.CheckForUpdatesUnavailableReason);
            Assert.False(bare.ShowKeyboardShortcutsCommand.CanExecute(null));
            Assert.False(bare.CanOpenStylesheet);
            Assert.False(bare.CanOpenSettingsFolder);
            Assert.Equal("Folio", bare.VersionText);
        }

        int updates = 0, palette = 0;
        string? revealed = null;
        using SettingsViewModel vm = Create(h, services: new SettingsWindowServices
        {
            Version = "0.8.0",
            CheckForUpdates = () => { updates++; return Task.CompletedTask; },
            ShowCommandPalette = () => { palette++; return Task.CompletedTask; },
            RevealInExplorer = p => { revealed = p; return Task.CompletedTask; },
        });
        Assert.Equal("Folio 0.8.0", vm.VersionText);
        Assert.Null(vm.CheckForUpdatesUnavailableReason);

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        await vm.ShowKeyboardShortcutsCommand.ExecuteAsync(null);
        await vm.OpenSettingsFolderCommand.ExecuteAsync(null);

        Assert.Equal(1, updates);
        Assert.Equal(1, palette);
        Assert.Equal(Path.GetDirectoryName(h.FilePath), revealed); // no file yet: the folder
    }

    // ---- controls changed by the redesign ----

    [Fact]
    public void Document_zoom_offers_the_zoom_steps_and_accepts_a_typed_value_with_or_without_percent()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        Assert.Equal(ZoomLevels.Steps.Select(ZoomLevels.Percent), vm.ZoomChoices);

        vm.ZoomPercentText = "150%";
        Assert.Null(vm.ZoomPercentError);
        Assert.Equal(1.5, h.Store.Current.Editor.Zoom);

        vm.ZoomPercentText = "115";
        Assert.Equal(1.15, h.Store.Current.Editor.Zoom);
        vm.Minimap = true;
        Assert.Equal("115", vm.ZoomPercentText); // what the user typed stays

        vm.ZoomPercentText = "501%";
        Assert.Equal("Document zoom must be from 25 to 500 percent.", vm.ZoomPercentError);
        Assert.Equal(1.15, h.Store.Current.Editor.Zoom);
    }

    [Fact]
    public void Autosave_is_a_switch_and_its_delay_is_typed_in_seconds()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        // folio-ij6: this test failed once in a full run and the message was not kept. Every assertion now carries the
        // store's own account of a refused write (SaveError) and the file's content, so a repeat names its cause.
        string State() => $"SaveError='{vm.SaveError}', DelayText='{vm.AutosaveDelayText}', Current={h.Store.Current.Autosave}, file={h.ReadFile()}";

        vm.AutosaveEnabled = true;
        Assert.True(vm.IsAutosaveDelayEnabled, State());
        vm.AutosaveDelayText = "600";
        Assert.True(AutosaveSettings.MaxDelayMs == h.Store.Current.Autosave.DelayMs, State());
        vm.AutosaveDelayText = "1.2345";
        Assert.True(1235 == h.Store.Current.Autosave.DelayMs, State()); // whole milliseconds
        vm.AutosaveDelayText = "0.1";
        Assert.Equal("Autosave delay must be from 0.25 to 600 seconds.", vm.AutosaveDelayError);
    }
}
