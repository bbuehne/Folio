using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using WatchMode = Folio.Core.Changes.WatchMode;
using Xunit;
using static Folio.ViewModels.Tests.SettingsHarness;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

public sealed class SettingsViewModelTests
{
    private static SettingsViewModel Create(SettingsHarness h, FakeDispatcher? dispatcher = null, FakeDialogs? dialogs = null, Func<string, Task>? open = null) =>
        new(h.Store, dispatcher ?? new FakeDispatcher(), dialogs ?? new FakeDialogs(), open);

    private static JsonNode ReadJson(SettingsHarness h) => JsonNode.Parse(h.ReadFile()!)!;

    // ---- store to controls ----

    [Fact]
    public void Controls_show_the_defaults_when_there_is_no_settings_file()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Equal(ThemeMode.System, vm.Theme);
        Assert.Equal(DefaultViewMode.Rendered, vm.DefaultViewMode); // ADR 0733
        Assert.Equal([DefaultViewMode.Rendered, DefaultViewMode.Split, DefaultViewMode.Raw], vm.DefaultViewModeChoices.Select(c => c.Value));
        Assert.Equal(ChangeMarksMode.UntilNextWrite, vm.ChangeMarks); // ADR 0834
        Assert.Equal([ChangeMarksMode.UntilNextWrite, ChangeMarksMode.UntilCleared, ChangeMarksMode.Fade], vm.ChangeMarksChoices.Select(c => c.Value));
        Assert.Equal(WatchMode.Live, vm.WatchModeDefault); // ADR 0838 (replaced AutoReloadWhenClean)
        Assert.Equal([WatchMode.Live, WatchMode.Monitored, WatchMode.Static], vm.WatchModeChoices.Select(c => c.Value));
        Assert.True(vm.HotExit);
        Assert.False(vm.AutosaveEnabled);
        Assert.False(vm.IsAutosaveDelayEnabled);
        Assert.Equal("1", vm.AutosaveDelayText); // seconds (folio-5l5); stored as 1000 ms
        Assert.True(vm.WordWrap);
        Assert.False(vm.Minimap);
        Assert.True(vm.LineNumbers);
        Assert.Equal("14", vm.FontSizeText);
        Assert.Equal("100%", vm.ZoomPercentText);
        Assert.False(vm.AllowRemoteContent);
        Assert.True(vm.CustomCss);
        Assert.True(vm.ScriptsEnabledByDefault);
        Assert.False(vm.HtmlAllowRemoteContent);
        Assert.Equal("5", vm.PreviewThresholdMibText);
        Assert.False(vm.AssociateMarkdown || vm.AssociateHtml || vm.AssociateLatex || vm.AssociateText); // all off (ADR 0828, ADR 0839)
        Assert.False(vm.FolioOnPath); // opt-in (owner decision q15)
        Assert.False(vm.ExplorerPreview); // opt-in (ADR 0736)
        Assert.True(vm.IsEditable);
        Assert.False(vm.HasDiagnostics);
        Assert.Null(h.ReadFile()); // Opening the window never creates the file.
    }

    [Fact]
    public void Controls_show_the_values_in_the_file()
    {
        using var h = new SettingsHarness("""
            {
              "theme": "dark", "hotExit": false, "autosave": { "enabled": true, "delayMs": 2500 },
              "editor": { "fontSize": 18, "zoom": 1.25, "minimap": true },
              "largeFile": { "previewThresholdBytes": 1048576 },
              "fileAssociations": { "latex": true }
            }
            """);
        using SettingsViewModel vm = Create(h);

        Assert.Equal(ThemeMode.Dark, vm.Theme);
        Assert.False(vm.HotExit);
        Assert.True(vm.AutosaveEnabled);
        Assert.True(vm.IsAutosaveDelayEnabled);
        Assert.Equal("2.5", vm.AutosaveDelayText);
        Assert.Equal("18", vm.FontSizeText);
        Assert.Equal("125%", vm.ZoomPercentText);
        Assert.True(vm.Minimap);
        Assert.Equal("1", vm.PreviewThresholdMibText);
        Assert.True(vm.AssociateLatex); // the saved fileAssociations.latex applies again (ADR 0828)
    }

    [Fact]
    public void A_settings_file_from_the_time_of_the_removed_latex_toggle_shows_it_again_and_keeps_it_on_write()
    {
        // ADR 0200 removed the .tex association toggle but kept its key on write; ADR 0828 brings the toggle back, so a value
        // saved back then applies again: no diagnostic, the control shows it, and it survives writes of other settings.
        using var h = new SettingsHarness("""{ "fileAssociations": { "markdown": false, "latex": true } }""");
        using SettingsViewModel vm = Create(h);
        Assert.False(vm.HasDiagnostics);
        Assert.Empty(h.Store.Diagnostics);
        Assert.True(vm.AssociateLatex);
        Assert.True(h.Store.Current.FileAssociations.Latex);

        vm.AssociateMarkdown = true;

        JsonNode json = ReadJson(h);
        Assert.True((bool?)json["fileAssociations"]!["markdown"]);
        Assert.True((bool?)json["fileAssociations"]!["latex"]);
        Assert.False(vm.HasDiagnostics);

        vm.AssociateLatex = false;
        Assert.False(h.Store.Current.FileAssociations.Latex);
        Assert.False((bool?)ReadJson(h)["fileAssociations"]!["latex"]);
    }

    [Fact]
    public void The_text_association_shows_the_saved_value_and_writes_back_both_ways()
    {
        using var h = new SettingsHarness("""{ "fileAssociations": { "text": true } }""");
        using SettingsViewModel vm = Create(h);
        Assert.True(vm.AssociateText);
        Assert.False(vm.AssociateMarkdown || vm.AssociateHtml || vm.AssociateLatex);
        Assert.False(vm.HasDiagnostics);

        vm.AssociateText = false;
        Assert.False(h.Store.Current.FileAssociations.Text);
        Assert.False((bool?)ReadJson(h)["fileAssociations"]!["text"]);

        vm.AssociateText = true;
        Assert.True(h.Store.Current.FileAssociations.Text);
        Assert.True((bool?)ReadJson(h)["fileAssociations"]!["text"]);
        Assert.Equal("Text and config files", SettingsCatalog.Rows.Single(r => r.Id == "fileAssociations.text").Label);
    }

    // ---- controls to file ----

    [Fact]
    public void Every_control_writes_its_own_key_and_nothing_else()
    {
        using var h = new SettingsHarness("""{ "futureKey": { "x": 1 } }""");
        using SettingsViewModel vm = Create(h);

        vm.Theme = ThemeMode.Dark;
        vm.DefaultViewMode = DefaultViewMode.Split;
        vm.ChangeMarks = ChangeMarksMode.UntilCleared;
        vm.WatchModeDefault = WatchMode.Static;
        vm.HotExit = false;
        vm.AutosaveEnabled = true;
        vm.AutosaveDelayText = "3";
        vm.WordWrap = false;
        vm.Minimap = true;
        vm.LineNumbers = false;
        vm.FontSizeText = "20";
        vm.ZoomPercentText = "150";
        vm.AllowRemoteContent = true;
        vm.CustomCss = false;
        vm.ScriptsEnabledByDefault = false;
        vm.HtmlAllowRemoteContent = true;
        vm.PreviewThresholdMibText = "10";
        vm.AssociateMarkdown = true;
        vm.AssociateHtml = true;
        vm.AssociateLatex = true;
        vm.AssociateText = true;
        vm.AssociateFolders = true;
        vm.FolioOnPath = true;
        vm.ExplorerPreview = true;

        FolioSettings s = h.Store.Current;
        Assert.Equal(ThemeMode.Dark, s.Theme);
        Assert.Equal(DefaultViewMode.Split, s.View.DefaultMode);
        Assert.Equal(ChangeMarksMode.UntilCleared, s.Editor.ChangeMarks);
        Assert.Equal(WatchMode.Static, s.WatchModeDefault);
        Assert.False(s.HotExit);
        Assert.True(s.Autosave.Enabled);
        Assert.Equal(3000, s.Autosave.DelayMs);
        Assert.False(s.Editor.WordWrap);
        Assert.True(s.Editor.Minimap);
        Assert.False(s.Editor.LineNumbers);
        Assert.Equal(20, s.Editor.FontSize);
        Assert.Equal(1.5, s.Editor.Zoom);
        Assert.True(s.Markdown.AllowRemoteContent);
        Assert.False(s.Markdown.CustomCss);
        Assert.False(s.Html.ScriptsEnabledByDefault);
        Assert.True(s.Html.AllowRemoteContent);
        Assert.Equal(10L * 1024 * 1024, s.LargeFile.PreviewThresholdBytes);
        Assert.True(s.FileAssociations.Markdown && s.FileAssociations.Html && s.FileAssociations.Latex);
        Assert.True((bool?)ReadJson(h)["fileAssociations"]!["latex"]);
        Assert.True(s.FileAssociations.Text);
        Assert.True((bool?)ReadJson(h)["fileAssociations"]!["text"]);
        Assert.True(s.FileAssociations.Folders);
        Assert.True((bool?)ReadJson(h)["fileAssociations"]!["folders"]);
        Assert.True(s.Shell.FolioOnPath);

        JsonNode json = ReadJson(h);
        Assert.True((bool?)json["shell"]!["folioOnPath"]);
        Assert.True(s.Shell.ExplorerPreview);
        Assert.True((bool?)json["shell"]!["explorerPreview"]);
        Assert.Equal("dark", (string?)json["theme"]);
        Assert.Equal("split", (string?)json["view"]!["defaultMode"]);
        Assert.Equal(1, (int?)json["futureKey"]!["x"]); // unknown keys survive
        Assert.Equal(20, (int?)json["editor"]!["fontSize"]);
        Assert.Equal(3000, (int?)json["autosave"]!["delayMs"]);
    }

    [Fact]
    public void Turning_a_setting_back_to_its_default_is_written_as_the_default()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.Minimap = true;
        vm.Minimap = false;

        Assert.False(h.Store.Current.Editor.Minimap);
        Assert.False(vm.Minimap);
    }

    [Fact]
    public void Writing_a_value_the_window_already_shows_does_not_touch_the_file()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.WordWrap = true; // already true
        vm.FontSizeText = "14"; // already 14

        Assert.Null(h.ReadFile());
    }

    // ---- validation ----

    [Theory]
    [InlineData("5")]
    [InlineData("73")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("12.5")]
    public void An_invalid_font_size_shows_a_message_and_is_not_written(string typed)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.FontSizeText = typed;

        Assert.NotNull(vm.FontSizeError);
        Assert.Contains("Font size", vm.FontSizeError);
        Assert.Equal(14, h.Store.Current.Editor.FontSize);
        Assert.Null(h.ReadFile());
        Assert.Equal(typed, vm.FontSizeText); // what the user typed stays visible while it is wrong
    }

    [Fact]
    public void A_valid_value_clears_the_message_and_is_written()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.FontSizeText = "99";
        Assert.NotNull(vm.FontSizeError);

        vm.FontSizeText = "16";

        Assert.Null(vm.FontSizeError);
        Assert.Equal(16, h.Store.Current.Editor.FontSize);
    }

    [Theory]
    [InlineData("ZoomPercentText", "24")]
    [InlineData("ZoomPercentText", "501")]
    [InlineData("AutosaveDelayText", "0.249")]
    [InlineData("AutosaveDelayText", "600.001")]
    [InlineData("ZoomPercentText", "24%")]
    [InlineData("ZoomPercentText", "%")]
    [InlineData("PreviewThresholdMibText", "0.01")]
    [InlineData("PreviewThresholdMibText", "9999999")]
    [InlineData("PreviewThresholdMibText", "nope")]
    public void Out_of_range_numbers_are_rejected_for_every_numeric_field(string property, string typed)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        typeof(SettingsViewModel).GetProperty(property)!.SetValue(vm, typed);

        string? error = property switch
        {
            "ZoomPercentText" => vm.ZoomPercentError,
            "AutosaveDelayText" => vm.AutosaveDelayError,
            _ => vm.PreviewThresholdError,
        };
        Assert.NotNull(error);
        Assert.Null(h.ReadFile());
    }

    // ---- sites whose links open without asking (html.openLinksWithoutAsking, ADR 0857) ----

    [Fact]
    public void Sites_opened_without_asking_are_listed_added_in_one_form_removed_and_reset()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        Assert.Equal("privacy", vm.Rows["html.openLinksWithoutAsking"].Info.PageId);
        Assert.Empty(vm.LinkSites.Rows);

        vm.LinkSites.NewText = "https://Example.com/";
        vm.LinkSites.AddCommand.Execute(null);
        vm.LinkSites.NewText = "http://localhost:3000";
        vm.LinkSites.AddCommand.Execute(null);
        Assert.Equal(["https://example.com", "http://localhost:3000"], h.Store.Current.Html.OpenLinksWithoutAsking);
        Assert.Equal(["https://example.com", "http://localhost:3000"], vm.LinkSites.Rows.Select(r => r.Text));

        vm.LinkSites.NewText = "example.com";
        vm.LinkSites.AddCommand.Execute(null);
        Assert.Contains("https://", vm.LinkSites.NewError, StringComparison.Ordinal);

        vm.LinkSites.Rows[0].RemoveCommand.Execute(null);
        Assert.Equal(["http://localhost:3000"], h.Store.Current.Html.OpenLinksWithoutAsking);
        Assert.True(h.Store.ResetToDefault("html.openLinksWithoutAsking").Success);
        Assert.Empty(vm.LinkSites.Rows);
    }

    // ---- project folders whose files programs may open without a question (connections.openRequestFolders, ADR 0881) ----

    [Fact]
    public void Folders_that_programs_may_open_files_of_are_listed_added_in_one_form_and_removed()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        Assert.False(vm.OpenRequests);
        vm.OpenRequests = true;
        Assert.True(h.Store.Current.Connections.OpenRequests);
        Assert.Equal("connections", vm.Rows["connections.openRequestFolders"].Info.PageId);
        Assert.Empty(vm.OpenRequestFolderList.Rows);

        string folder = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        vm.OpenRequestFolderList.NewText = folder + Path.DirectorySeparatorChar;
        vm.OpenRequestFolderList.AddCommand.Execute(null);
        Assert.Equal(folder, Assert.Single(h.Store.Current.Connections.OpenRequestFolders), ignoreCase: true);

        vm.OpenRequestFolderList.NewText = Path.GetPathRoot(folder)!;
        vm.OpenRequestFolderList.AddCommand.Execute(null);
        Assert.NotEqual(string.Empty, vm.OpenRequestFolderList.NewError);
        Assert.Single(h.Store.Current.Connections.OpenRequestFolders);

        // Allowed in the bar meanwhile: the open settings window follows.
        Assert.True(h.Store.Update(s => s with { Connections = s.Connections with { OpenRequestFolders = [] } }).Success);
        Assert.Empty(vm.OpenRequestFolderList.Rows);
    }

    // ---- the user's excluded names (history.exclude, folio-a0n.4) ----

    private static string[] StoredExclusions(SettingsHarness h) => [.. h.Store.Current.History.Exclude];

    [Fact]
    public void The_excluded_names_list_starts_empty_and_has_a_row_in_the_catalog()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Empty(vm.UserHistoryExclusions.Rows);
        Assert.False(vm.UserHistoryExclusions.HasItems);
        Assert.Equal("No names added yet.", vm.UserHistoryExclusions.Summary);
        Assert.False(vm.UserHistoryExclusions.AddCommand.CanExecute(null));
        Assert.Equal("files.history", vm.Rows["history.exclude"].Info.GroupId);
        Assert.Equal("None", vm.Rows["history.exclude"].Info.Format!(FolioSettings.Defaults));
    }

    [Fact]
    public void Adding_a_name_saves_it_trimmed_clears_the_box_and_adds_a_row()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.UserHistoryExclusions.NewText = "  *.secret ";
        Assert.True(vm.UserHistoryExclusions.AddCommand.CanExecute(null));
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        Assert.Equal(["*.secret"], StoredExclusions(h));
        Assert.Equal(["*.secret"], vm.UserHistoryExclusions.Rows.Select(r => r.Text));
        Assert.Equal(string.Empty, vm.UserHistoryExclusions.NewText);
        Assert.Null(vm.UserHistoryExclusions.NewError);
        Assert.Equal("1 name added.", vm.UserHistoryExclusions.Summary);
        Assert.Equal("Excluded name *.secret", vm.UserHistoryExclusions.Rows[0].EditName);
        Assert.Equal(["*.secret"], ReadJson(h)["history"]!["exclude"]!.AsArray().Select(n => (string)n!));
    }

    [Theory]
    [InlineData("a/b", "separator")]
    [InlineData("a:b", "cannot contain")]
    [InlineData("name.", "end with a dot")]
    public void Adding_an_invalid_name_shows_the_reason_and_saves_nothing(string typed, string reason)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.UserHistoryExclusions.NewText = typed;
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        Assert.Contains(reason, vm.UserHistoryExclusions.NewError, StringComparison.Ordinal);
        Assert.Equal(typed, vm.UserHistoryExclusions.NewText); // kept so it can be corrected
        Assert.Empty(vm.UserHistoryExclusions.Rows);
        Assert.Null(h.ReadFile());

        vm.UserHistoryExclusions.NewText = typed + "x"; // typing clears the error
        Assert.Null(vm.UserHistoryExclusions.NewError);
    }

    [Fact]
    public void Adding_a_name_already_in_the_list_without_case_is_refused()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.UserHistoryExclusions.NewText = "*.secret";
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        vm.UserHistoryExclusions.NewText = "*.SECRET";
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        Assert.Equal("That name is already in the list.", vm.UserHistoryExclusions.NewError);
        Assert.Equal(["*.secret"], StoredExclusions(h));
    }

    [Fact]
    public void The_list_cannot_grow_past_the_limit()
    {
        using var h = new SettingsHarness();
        h.Store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(Enumerable.Range(0, HistorySettings.MaxExcludePatterns).Select(i => "n" + i)) } });
        using SettingsViewModel vm = Create(h);
        Assert.Equal(HistorySettings.MaxExcludePatterns, vm.UserHistoryExclusions.Rows.Count);

        vm.UserHistoryExclusions.NewText = "one-more";
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        Assert.Contains("at most 100", vm.UserHistoryExclusions.NewError, StringComparison.Ordinal);
        Assert.Equal(HistorySettings.MaxExcludePatterns, StoredExclusions(h).Length);
    }

    [Fact]
    public void Editing_a_row_saves_a_valid_pattern_and_keeps_an_invalid_one_out_of_the_file()
    {
        using var h = new SettingsHarness();
        h.Store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["*.secret", "b.txt"]) } });
        using SettingsViewModel vm = Create(h);
        StringListRowViewModel row = vm.UserHistoryExclusions.Rows[0];

        row.Text = "*.private";
        Assert.Null(row.Error);
        Assert.Equal(["*.private", "b.txt"], StoredExclusions(h));
        Assert.Same(row, vm.UserHistoryExclusions.Rows[0]); // the edited row is kept, not rebuilt

        row.Text = "a/b";
        Assert.NotNull(row.Error);
        Assert.True(row.HasError);
        Assert.Equal("a/b", row.Text);
        Assert.Equal(["*.private", "b.txt"], StoredExclusions(h)); // the invalid text is not saved
        Assert.Equal("*.private", row.CommittedText);

        row.Text = "";
        Assert.Contains("empty", row.Error, StringComparison.Ordinal);
        Assert.Equal(["*.private", "b.txt"], StoredExclusions(h));

        row.Text = "B.TXT"; // another row's name
        Assert.Equal("That name is already in the list.", row.Error);

        row.Text = "*.private "; // trimmed: equals what is stored, so valid and no change
        Assert.Null(row.Error);
        Assert.Equal(["*.private", "b.txt"], StoredExclusions(h));
    }

    [Fact]
    public void A_half_typed_invalid_edit_survives_other_settings_changing_and_never_blocks_saving_valid_names()
    {
        using var h = new SettingsHarness();
        h.Store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["a", "b"]) } });
        using SettingsViewModel vm = Create(h);
        vm.UserHistoryExclusions.Rows[0].Text = "a/";
        Assert.NotNull(vm.UserHistoryExclusions.Rows[0].Error);

        vm.WordWrap = !vm.WordWrap; // an unrelated setting reloads the window: the list is the same, so the row is left as typed
        Assert.Equal("a/", vm.UserHistoryExclusions.Rows[0].Text);
        Assert.NotNull(vm.UserHistoryExclusions.Rows[0].Error);

        vm.UserHistoryExclusions.NewText = "c";
        vm.UserHistoryExclusions.AddCommand.Execute(null);

        Assert.Equal(["a", "b", "c"], StoredExclusions(h));
        Assert.Equal(["a", "b", "c"], vm.UserHistoryExclusions.Rows.Select(r => r.CommittedText));
    }

    [Fact]
    public void Removing_a_row_saves_the_rest_and_the_last_one_leaves_the_default()
    {
        using var h = new SettingsHarness();
        h.Store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["a", "b"]) } });
        using SettingsViewModel vm = Create(h);
        Assert.Equal("Remove a from the excluded names", vm.UserHistoryExclusions.Rows[0].RemoveName);

        vm.UserHistoryExclusions.Rows[0].RemoveCommand.Execute(null);
        Assert.Equal(["b"], StoredExclusions(h));
        Assert.Equal(["b"], vm.UserHistoryExclusions.Rows.Select(r => r.Text));

        vm.UserHistoryExclusions.Rows[0].RemoveCommand.Execute(null);
        Assert.Empty(StoredExclusions(h));
        Assert.Empty(vm.UserHistoryExclusions.Rows);
        Assert.Equal("No names added yet.", vm.UserHistoryExclusions.Summary);
    }

    [Fact]
    public void The_list_follows_the_store_when_the_file_changes_elsewhere()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        h.Store.Update(s => s with { History = s.History with { Exclude = StringListSetting.From(["x"]) } });

        Assert.Equal(["x"], vm.UserHistoryExclusions.Rows.Select(r => r.Text));
        Assert.True(vm.UserHistoryExclusions.HasItems);
    }

    // ---- the skipped folders (search.excludedFolders, folio-y2u.12) ----

    private static string[] StoredFolders(SettingsHarness h) => [.. h.Store.Current.Search.ExcludedFolders];

    [Fact]
    public void The_skipped_folders_list_shows_the_four_defaults_and_has_a_row_in_the_catalog()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        Assert.Equal(["node_modules", ".git", "bin", "obj"], vm.ExcludedFolders.Rows.Select(r => r.Text));
        Assert.Equal("4 folders.", vm.ExcludedFolders.Summary);
        Assert.False(vm.ExcludedFolders.AddCommand.CanExecute(null));
        Assert.Equal("files.search", vm.Rows["search.excludedFolders"].Info.GroupId);
        Assert.Equal("4 folders", vm.Rows["search.excludedFolders"].Info.Format!(FolioSettings.Defaults));
        Assert.Equal("Skipped folder .git", vm.ExcludedFolders.Rows[1].EditName);
    }

    [Fact]
    public void A_skipped_folder_is_trimmed_added_and_saved_and_a_duplicate_without_case_is_refused()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.ExcludedFolders.NewText = "  dist ";
        Assert.True(vm.ExcludedFolders.AddCommand.CanExecute(null));
        vm.ExcludedFolders.AddCommand.Execute(null);

        Assert.Equal(["node_modules", ".git", "bin", "obj", "dist"], StoredFolders(h));
        Assert.Equal(string.Empty, vm.ExcludedFolders.NewText);
        Assert.Equal("5 folders.", vm.ExcludedFolders.Summary);

        vm.ExcludedFolders.NewText = "DIST";
        vm.ExcludedFolders.AddCommand.Execute(null);
        Assert.Equal("That folder is already in the list.", vm.ExcludedFolders.NewError);
        Assert.Equal(5, StoredFolders(h).Length);
    }

    [Theory]
    [InlineData("src/lib", "folder separator")]
    [InlineData("a*", "cannot contain")]
    [InlineData(" ", "cannot be empty")]
    public void An_invalid_skipped_folder_shows_why_and_is_not_saved(string typed, string reason)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.ExcludedFolders.NewText = typed;
        vm.ExcludedFolders.AddCommand.Execute(null);

        Assert.Contains(reason, vm.ExcludedFolders.NewError, StringComparison.Ordinal);
        Assert.Equal(typed, vm.ExcludedFolders.NewText);
        Assert.Equal(4, StoredFolders(h).Length);

        vm.ExcludedFolders.NewText = typed + "x"; // typing clears the error
        Assert.Null(vm.ExcludedFolders.NewError);
    }

    [Fact]
    public void A_skipped_folder_can_be_edited_and_removed_and_the_list_can_be_emptied()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        StringListRowViewModel row = vm.ExcludedFolders.Rows[0];
        row.Text = " vendor ";
        Assert.Equal(["vendor", ".git", "bin", "obj"], StoredFolders(h));
        Assert.Same(row, vm.ExcludedFolders.Rows[0]); // the edited row is kept, not rebuilt

        row.Text = "a/b";
        Assert.NotNull(row.Error);
        Assert.Equal(["vendor", ".git", "bin", "obj"], StoredFolders(h));

        Assert.Equal("Remove .git from the skipped folders", vm.ExcludedFolders.Rows[1].RemoveName);
        while (vm.ExcludedFolders.Rows.Count > 0)
        {
            vm.ExcludedFolders.Rows[0].RemoveCommand.Execute(null);
        }

        Assert.Empty(StoredFolders(h));
        Assert.False(vm.ExcludedFolders.HasItems);
        Assert.StartsWith("No folders are skipped", vm.ExcludedFolders.Summary, StringComparison.Ordinal);
        Assert.Contains("\"excludedFolders\"", h.ReadFile(), StringComparison.Ordinal); // an empty list differs from the default, so it is written
    }

    [Fact]
    public void Reset_to_default_restores_the_four_names_and_the_list_follows_the_store()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        h.Store.Update(s => s with { Search = s.Search with { ExcludedFolders = StringListSetting.From(["x"]) } });
        Assert.Equal(["x"], vm.ExcludedFolders.Rows.Select(r => r.Text));
        Assert.True(vm.Rows["search.excludedFolders"].IsChanged);

        h.Store.ResetToDefault("search.excludedFolders");

        Assert.Equal(["node_modules", ".git", "bin", "obj"], vm.ExcludedFolders.Rows.Select(r => r.Text));
        Assert.False(vm.Rows["search.excludedFolders"].IsChanged);
    }

    [Fact]
    public void The_skipped_folders_row_is_found_by_settings_search()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        foreach (string term in new[] { "node_modules", "quick open", "find in files", "skip" })
        {
            vm.SearchText = term;
            Assert.True(vm.Rows["search.excludedFolders"].IsVisible, term);
        }
    }

    [Fact]
    public void Range_ends_are_accepted()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.FontSizeText = "6";
        vm.ZoomPercentText = "500";
        vm.AutosaveDelayText = "0.25";
        vm.PreviewThresholdMibText = "0.0625";

        Assert.Null(vm.FontSizeError);
        Assert.Null(vm.ZoomPercentError);
        Assert.Null(vm.AutosaveDelayError);
        Assert.Null(vm.PreviewThresholdError);
        Assert.Equal(6, h.Store.Current.Editor.FontSize);
        Assert.Equal(5.0, h.Store.Current.Editor.Zoom);
        Assert.Equal(250, h.Store.Current.Autosave.DelayMs);
        Assert.Equal(LargeFileSettings.MinPreviewThresholdBytes, h.Store.Current.LargeFile.PreviewThresholdBytes);
    }

    [Fact]
    public void Text_the_user_is_still_typing_survives_an_unrelated_change()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        vm.FontSizeText = "1"; // wrong, still being typed

        vm.Minimap = true;

        Assert.Equal("1", vm.FontSizeText);
        Assert.NotNull(vm.FontSizeError);
    }

    [Fact]
    public void The_way_the_user_wrote_a_valid_number_is_kept()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        vm.ZoomPercentText = "125.0";
        vm.Minimap = true;

        Assert.Equal("125.0", vm.ZoomPercentText);
        Assert.Equal(1.25, h.Store.Current.Editor.Zoom);
    }

    // ---- store changes made elsewhere ----

    [Fact]
    public async Task An_external_edit_of_the_file_refreshes_the_window()
    {
        using var h = new SettingsHarness(watch: true);
        using SettingsViewModel vm = Create(h);
        // The store raises its change on the watcher's thread-pool thread and the test dispatcher runs the reload inline there,
        // so PropertyChanged arrives off the test thread and the window is refreshed key by key: FontSizeText is set before
        // Theme's notification and the whole reload is not finished when FontSizeText first reads "22". Collect the names in
        // a thread-safe queue and wait for the complete refreshed state, then assert (folio-8gx.15).
        var changes = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        vm.PropertyChanged += (_, e) => changes.Enqueue(e.PropertyName);

        h.WriteFile("""{ "theme": "light", "editor": { "fontSize": 22, "minimap": true } }""");

        await WaitUntilAsync(
            () => vm.FontSizeText == "22" && vm.Theme == ThemeMode.Light && vm.Minimap && changes.Contains(nameof(SettingsViewModel.FontSizeText)),
            "the window to show the edited font size, theme and minimap");
        Assert.Equal(ThemeMode.Light, vm.Theme);
        Assert.True(vm.Minimap);
        Assert.Contains(nameof(SettingsViewModel.FontSizeText), changes);
    }

    [Fact]
    public async Task An_external_edit_replaces_a_wrong_value_the_user_had_typed_for_that_key()
    {
        using var h = new SettingsHarness(watch: true);
        using SettingsViewModel vm = Create(h);
        vm.FontSizeText = "1";

        h.WriteFile("""{ "editor": { "fontSize": 30 } }""");

        await WaitUntilAsync(() => vm.FontSizeText == "30", "the edited font size");
        Assert.Null(vm.FontSizeError);
    }

    [Fact]
    public void Store_events_are_applied_on_the_dispatcher()
    {
        using var h = new SettingsHarness();
        var dispatcher = new FakeDispatcher();
        using SettingsViewModel vm = Create(h, dispatcher);
        dispatcher.Deferred = true;

        h.Store.Update(s => s with { Editor = s.Editor with { FontSize = 30 } }); // as if from the watcher thread

        Assert.Equal("14", vm.FontSizeText);
        Assert.True(dispatcher.Pending > 0);
        dispatcher.Pump();
        Assert.Equal("30", vm.FontSizeText);
    }

    [Fact]
    public void Disposing_stops_following_the_store_and_raises_Disposed_once()
    {
        using var h = new SettingsHarness();
        SettingsViewModel vm = Create(h);
        int disposed = 0;
        vm.Disposed += (_, _) => disposed++;

        vm.Dispose();
        vm.Dispose();
        h.Store.Update(s => s with { Editor = s.Editor with { FontSize = 30 } });

        Assert.Equal(1, disposed);
        Assert.Equal("14", vm.FontSizeText);
    }

    // ---- an unusable file ----

    [Fact]
    public void An_invalid_file_shows_the_diagnostic_disables_editing_and_is_never_overwritten()
    {
        const string broken = "{ \"theme\": ";
        using var h = new SettingsHarness(broken);
        using SettingsViewModel vm = Create(h);

        Assert.True(vm.HasBlockingProblem);
        Assert.False(vm.IsEditable);
        Assert.True(vm.HasDiagnostics);
        Assert.Contains(vm.DiagnosticLines, l => l.StartsWith("Error", StringComparison.Ordinal));

        vm.Theme = ThemeMode.Dark; // a control that is somehow still driven

        Assert.Equal(broken, h.ReadFile());
        Assert.NotNull(vm.SaveError);
        Assert.Equal(ThemeMode.System, vm.Theme); // the control shows what is really in effect
    }

    [Fact]
    public async Task Fixing_the_file_by_hand_makes_the_window_editable_again()
    {
        using var h = new SettingsHarness("{ nope", watch: true);
        using SettingsViewModel vm = Create(h);
        Assert.True(vm.HasBlockingProblem);

        h.WriteFile("""{ "theme": "dark" }""");

        await WaitUntilAsync(() => vm.IsEditable, "the window to become editable");
        Assert.False(vm.HasDiagnostics);
        Assert.Equal(ThemeMode.Dark, vm.Theme);
    }

    [Fact]
    public void A_warning_for_one_key_is_shown_but_the_rest_stays_editable()
    {
        using var h = new SettingsHarness("""{ "editor": { "fontSize": "huge" } }""");
        using SettingsViewModel vm = Create(h);

        Assert.True(vm.HasDiagnostics);
        Assert.False(vm.HasBlockingProblem);
        Assert.True(vm.IsEditable);
        Assert.Contains(vm.DiagnosticLines, l => l.Contains("editor.fontSize", StringComparison.Ordinal));
        Assert.Equal("14", vm.FontSizeText); // the default is in effect for that key

        vm.Minimap = true;
        Assert.True(h.Store.Current.Editor.Minimap);
    }

    [Fact]
    public async Task Reset_moves_the_broken_file_aside_after_confirmation_and_editing_resumes()
    {
        const string broken = "{ \"theme\": ";
        using var h = new SettingsHarness(broken, watch: true);
        var dialogs = new FakeDialogs();
        dialogs.ConfirmAnswers.Enqueue(true);
        using SettingsViewModel vm = Create(h, dialogs: dialogs);

        await vm.ResetSettingsFileCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Confirms);
        string[] backups = Directory.GetFiles(Path.GetDirectoryName(h.FilePath)!, "settings.json.invalid-*");
        Assert.Single(backups);
        Assert.Equal(broken, await File.ReadAllTextAsync(backups[0], Ct));
        await WaitUntilAsync(() => vm.IsEditable, "the window to become editable");
        Assert.False(vm.HasDiagnostics);

        vm.Theme = ThemeMode.Light;
        Assert.Equal("light", (string?)ReadJson(h)["theme"]);
    }

    [Fact]
    public async Task Declining_the_reset_leaves_the_file_alone()
    {
        const string broken = "{ nope";
        using var h = new SettingsHarness(broken);
        var dialogs = new FakeDialogs();
        dialogs.ConfirmAnswers.Enqueue(false);
        using SettingsViewModel vm = Create(h, dialogs: dialogs);

        await vm.ResetSettingsFileCommand.ExecuteAsync(null);

        Assert.Equal(broken, h.ReadFile());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(h.FilePath)!, "settings.json.invalid-*"));
        Assert.True(vm.HasBlockingProblem);
    }

    [Fact]
    public void Reset_is_only_available_when_the_file_is_unusable()
    {
        using var good = new SettingsHarness("""{ "theme": "dark" }""");
        using SettingsViewModel okModel = Create(good);
        Assert.False(okModel.ResetSettingsFileCommand.CanExecute(null));

        using var bad = new SettingsHarness("{ nope");
        using SettingsViewModel badModel = Create(bad);
        Assert.True(badModel.ResetSettingsFileCommand.CanExecute(null));
    }

    // ---- open settings.json ----

    [Fact]
    public async Task Open_settings_file_creates_an_empty_object_when_there_is_no_file_and_opens_it()
    {
        using var h = new SettingsHarness();
        string? opened = null;
        using SettingsViewModel vm = Create(h, open: p =>
        {
            opened = p;
            return Task.CompletedTask;
        });

        await vm.OpenSettingsFileCommand.ExecuteAsync(null);

        Assert.Equal(h.FilePath, opened);
        Assert.Equal(new JsonObject().ToJsonString(), JsonNode.Parse(h.ReadFile()!)!.ToJsonString());
    }

    [Fact]
    public async Task Open_settings_file_never_changes_an_existing_file()
    {
        const string text = "{ // my notes\n \"theme\": \"dark\" }";
        using var h = new SettingsHarness(text);
        string? opened = null;
        using SettingsViewModel vm = Create(h, open: p =>
        {
            opened = p;
            return Task.CompletedTask;
        });

        await vm.OpenSettingsFileCommand.ExecuteAsync(null);

        Assert.Equal(h.FilePath, opened);
        Assert.Equal(text, h.ReadFile());
    }

    [Fact]
    public void Open_settings_file_is_unavailable_without_an_opener()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        Assert.False(vm.OpenSettingsFileCommand.CanExecute(null));
    }

    // ---- local history (folio-d64.1.2, ADR 0833) ----

    [Fact]
    public void Local_history_controls_show_the_defaults_and_write_their_keys()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);
        Assert.True(vm.HistoryEnabled);
        Assert.Equal("30", vm.HistoryMaxAgeDaysText);
        Assert.Equal("200", vm.HistoryMaxVersionsText);
        Assert.Equal("1024", vm.HistoryMaxTotalMibText);

        vm.HistoryEnabled = false;
        vm.HistoryMaxAgeDaysText = "7";
        vm.HistoryMaxVersionsText = "50";
        vm.HistoryMaxTotalMibText = "64";
        vm.CommitHistoryLimitsCommand.Execute(null); // leaving the field (folio-yzu.4)

        Assert.Equal(new HistorySettings { Enabled = false, MaxAgeDays = 7, MaxVersionsPerFile = 50, MaxTotalBytes = 64L * 1024 * 1024 }, h.Store.Current.History);
        Assert.Null(vm.HistoryMaxTotalError);
    }

    [Fact]
    public void Typing_a_history_limit_writes_nothing_until_the_field_is_left()
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        foreach (string typed in new[] { "", "1", "15", "150" })
        {
            vm.HistoryMaxAgeDaysText = typed;
            vm.HistoryMaxVersionsText = typed;
            vm.HistoryMaxTotalMibText = typed;
            Assert.Equal(new HistorySettings(), h.Store.Current.History); // a clean-up now would delete by "1", "15", ...
        }

        h.Store.Update(s => s with { Theme = Folio.Core.Settings.ThemeMode.Dark }); // something else changed: the typing stays
        Assert.Equal("150", vm.HistoryMaxAgeDaysText);
        Assert.Equal(new HistorySettings(), h.Store.Current.History);

        vm.CommitHistoryLimitsCommand.Execute(null);
        Assert.Equal(new HistorySettings { MaxAgeDays = 150, MaxVersionsPerFile = 150, MaxTotalBytes = 150L * 1024 * 1024 }, h.Store.Current.History);
        Assert.Equal("150", vm.HistoryMaxAgeDaysText);

        // Nothing typed since: leaving the field again writes nothing, not even over a value changed in the file meanwhile.
        h.Store.Update(s => s with { History = s.History with { MaxAgeDays = 60 } });
        vm.CommitHistoryLimitsCommand.Execute(null);
        Assert.Equal(60, h.Store.Current.History.MaxAgeDays);
        Assert.Equal("60", vm.HistoryMaxAgeDaysText);
    }

    [Theory]
    [InlineData(nameof(SettingsViewModel.HistoryMaxAgeDaysText), "0")]
    [InlineData(nameof(SettingsViewModel.HistoryMaxVersionsText), "ten")]
    [InlineData(nameof(SettingsViewModel.HistoryMaxTotalMibText), "1")]
    public void An_invalid_local_history_limit_shows_an_error_and_is_not_written(string property, string text)
    {
        using var h = new SettingsHarness();
        using SettingsViewModel vm = Create(h);

        typeof(SettingsViewModel).GetProperty(property)!.SetValue(vm, text);
        vm.CommitHistoryLimitsCommand.Execute(null);

        string? error = property switch
        {
            nameof(SettingsViewModel.HistoryMaxAgeDaysText) => vm.HistoryMaxAgeDaysError,
            nameof(SettingsViewModel.HistoryMaxVersionsText) => vm.HistoryMaxVersionsError,
            _ => vm.HistoryMaxTotalError,
        };
        Assert.NotNull(error);
        Assert.Equal(new HistorySettings(), h.Store.Current.History);
        Assert.Null(h.ReadFile());
    }
}
