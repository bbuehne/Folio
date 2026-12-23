using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The Keyboard settings page: changing, removing and resetting shortcuts, conflicts, and what is written to settings.json (folio-cb6, ADR 0866).</summary>
public sealed class ShortcutEditorTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly SettingsHarness _settings;
    private readonly SettingsViewModel _vm;
    private string? _typed;

    public ShortcutEditorTests() : this(null)
    {
    }

    private ShortcutEditorTests(string? json)
    {
        _settings = new SettingsHarness(json);
        _t.App.AttachSettings(_settings.Store, new NoSettingsPresenter());
        _vm = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs,
            services: new SettingsWindowServices { Commands = _t.App.Commands, CharacterTypedBy = _ => _typed });
    }

    private sealed class NoSettingsPresenter : ISettingsPresenter
    {
        public void Show(SettingsViewModel viewModel)
        {
        }
    }

    public void Dispose()
    {
        _vm.Dispose();
        _t.Dispose();
        _settings.Dispose();
    }

    private ShortcutEditorViewModel Editor => _vm.Shortcuts!;

    private ShortcutRowViewModel Row(string id) => Editor.Rows.Single(r => r.Id == id);

    private string? Shortcut(string id) => _t.App.Commands.TryGet(id, out FolioCommand? c) ? c!.Shortcut : throw new InvalidOperationException(id);

    private string StoredText => Stored!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private JsonObject? Stored => _settings.ReadFile() is { } text ? JsonNode.Parse(text)!["keyboard"]?["shortcuts"]?.AsObject() : null;

    private void Press(string id, string? gesture)
    {
        Editor.SelectedRow = Row(id);
        Editor.ChangeCommand.Execute(null);
        Assert.True(Editor.IsRecording);
        Editor.Record(gesture);
    }

    [Fact]
    public void Every_command_is_listed_and_scoped_keys_are_read_only()
    {
        Assert.Equal(_t.App.Commands.Commands.Select(c => c.Id), Editor.Rows.Select(r => r.Id));
        ShortcutRowViewModel rename = Row(CommandIds.WorkspaceRename);
        Assert.Equal(("F2", "Fixed, in the folder tree"), (rename.ShortcutText, rename.Note));
        Editor.SelectedRow = rename;
        Assert.False(Editor.ChangeCommand.CanExecute(null));
        Assert.False(Editor.RemoveCommand.CanExecute(null));
    }

    [Fact]
    public void A_new_key_is_stored_and_works_at_once()
    {
        Press(CommandIds.FileSave, "Ctrl+Alt+K");

        Assert.False(Editor.IsBusy);
        Assert.Equal("Ctrl+Alt+K", Shortcut(CommandIds.FileSave));
        Assert.Equal("""{"file.save":"Ctrl+Alt+K"}""", StoredText);
        Assert.Equal("Save, File, Ctrl+Alt+K, Changed", Row(CommandIds.FileSave).AccessibleName);
        Assert.Contains("Ctrl+Alt+K", Editor.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_of_another_command_moves_only_after_a_yes()
    {
        Press(CommandIds.FileSave, "Ctrl+O");
        Assert.True(Editor.IsAsking);
        Assert.Contains("\"Open File...\"", Editor.StatusText, StringComparison.Ordinal);
        Assert.Equal("Move it here", Editor.AcceptText);
        Assert.Equal("Ctrl+S", Shortcut(CommandIds.FileSave));

        Editor.CancelCommand.Execute(null);
        Assert.Null(Stored);

        Press(CommandIds.FileSave, "Ctrl+O");
        Editor.AcceptCommand.Execute(null);
        Assert.Equal(("Ctrl+O", null), (Shortcut(CommandIds.FileSave), Shortcut(CommandIds.FileOpen)));
        Assert.Equal("none", (string?)Stored!["file.open"]);
        Assert.False(Editor.HasProblems);
    }

    [Fact]
    public void Refused_keys_say_why_and_recording_goes_on()
    {
        Press(CommandIds.FileSave, "A");
        Assert.True(Editor.IsRecording);
        Assert.NotEmpty(Editor.ErrorText);
        Editor.Record(null);
        Assert.True(Editor.IsRecording);
        Editor.Record("Ctrl+Z");
        Assert.Contains("Undo", Editor.ErrorText, StringComparison.Ordinal);
        Editor.Record("Escape");
        Assert.False(Editor.IsBusy);
        Assert.Empty(Editor.ErrorText);
        Assert.Null(Stored);
    }

    [Fact]
    public void An_editor_key_and_an_AltGr_character_are_asked_about()
    {
        Press(CommandIds.FileSave, "Ctrl+B");
        Assert.Equal((true, "Use it anyway"), (Editor.IsAsking, Editor.AcceptText));
        Editor.CancelCommand.Execute(null);

        _typed = "@";
        Press(CommandIds.FileSave, "Ctrl+Alt+Q");
        Assert.Contains("types @", Editor.StatusText, StringComparison.Ordinal);
        Editor.AcceptCommand.Execute(null);
        Assert.Equal("Ctrl+Alt+Q", Shortcut(CommandIds.FileSave));
    }

    [Fact]
    public void Choosing_another_command_ends_the_question()
    {
        Press(CommandIds.FileSave, "Ctrl+O");
        Editor.SelectedRow = Row(CommandIds.FileNew);
        Assert.False(Editor.IsBusy);
        Assert.False(Editor.AcceptCommand.CanExecute(null));
    }

    [Fact]
    public void Remove_and_reset_one()
    {
        Editor.SelectedRow = Row(CommandIds.FileSave);
        Assert.False(Editor.ResetCommand.CanExecute(null));
        Editor.RemoveCommand.Execute(null);
        Assert.Null(Shortcut(CommandIds.FileSave));
        Assert.Equal("None", Row(CommandIds.FileSave).ShortcutText);
        Assert.False(Editor.RemoveCommand.CanExecute(null));

        Editor.ResetCommand.Execute(null);
        Assert.Equal("Ctrl+S", Shortcut(CommandIds.FileSave));
        Assert.Null(Stored); // the key is gone, not an empty object
    }

    [Fact]
    public void Resetting_a_key_that_another_command_has_now_asks()
    {
        Press(CommandIds.FileSave, "Ctrl+O");
        Editor.AcceptCommand.Execute(null);
        Editor.SelectedRow = Row(CommandIds.FileOpen);
        Editor.ResetCommand.Execute(null);
        Assert.True(Editor.IsAsking);
        Editor.AcceptCommand.Execute(null);
        Assert.Equal(("Ctrl+O", null), (Shortcut(CommandIds.FileOpen), Shortcut(CommandIds.FileSave)));
        Assert.Equal("""{"file.save":"none"}""", StoredText);
    }

    [Fact]
    public void Pressing_the_default_stores_nothing()
    {
        Press(CommandIds.FileSave, "Ctrl+J");
        Press(CommandIds.FileSave, "Ctrl+S");
        Assert.Null(Stored);
    }

    [Fact]
    public async Task Reset_all_asks_and_keeps_entries_of_commands_it_does_not_know()
    {
        _settings.Store.Update(s => s with
        {
            Keyboard = new KeyboardSettings { Shortcuts = ShortcutOverrides.From([new("file.save", "Ctrl+J"), new("z.future", "Ctrl+Q"), new("file.open", "none")]) },
        });
        Assert.Equal("Ctrl+J", Shortcut(CommandIds.FileSave));

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await Editor.ResetAllCommand.ExecuteAsync(null);
        Assert.Equal("Ctrl+J", Shortcut(CommandIds.FileSave));

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await Editor.ResetAllCommand.ExecuteAsync(null);
        Assert.Equal(("Ctrl+S", "Ctrl+O"), (Shortcut(CommandIds.FileSave), Shortcut(CommandIds.FileOpen)));
        Assert.Equal("""{"z.future":"Ctrl+Q"}""", StoredText);
    }

    [Fact]
    public async Task Resetting_the_page_keeps_unknown_entries_too()
    {
        _settings.Store.Update(s => s with { Keyboard = new KeyboardSettings { Shortcuts = ShortcutOverrides.From([new("file.save", "Ctrl+J"), new("z.future", "Ctrl+Q")]) } });
        _vm.ShowPage("keyboard");
        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await _vm.ResetPageCommand.ExecuteAsync(null);
        Assert.Equal("""{"z.future":"Ctrl+Q"}""", StoredText);
    }

    [Fact]
    public void A_file_with_two_commands_on_one_key_is_shown_and_mended_by_a_change()
    {
        using var other = new ShortcutEditorTests("""{"keyboard":{"shortcuts":{"file.save":"Ctrl+J","file.open":"Ctrl+J","file.new":7}},"future":1}""");
        Assert.Equal(("Ctrl+J", null, "Ctrl+N"), (other.Shortcut(CommandIds.FileOpen), other.Shortcut(CommandIds.FileSave), other.Shortcut(CommandIds.FileNew)));
        Assert.Contains("Save", other.Editor.ProblemsText, StringComparison.Ordinal);

        // A third command takes the key: both claims go, so none comes back by surprise.
        other.Press(CommandIds.FileClose, "Ctrl+J");
        other.Editor.AcceptCommand.Execute(null);
        Assert.Equal("Ctrl+J", other.Shortcut(CommandIds.FileClose));
        Assert.Equal("""{"file.save":"none","file.open":"none","file.new":7,"file.close":"Ctrl+J"}""", other.StoredText);
        Assert.Equal(1, (int)JsonNode.Parse(other._settings.ReadFile()!)!["future"]!);
    }

    [Fact]
    public void Search_finds_names_and_keys()
    {
        Editor.SearchText = "ctrl+s";
        Assert.Equal([CommandIds.FileSave], Editor.Rows.Select(r => r.Id));
        Assert.Same(Editor.Rows[0], Editor.SelectedRow);

        Press(CommandIds.FileSave, "Ctrl+J"); // no longer matches, but it is the one being worked on
        Assert.Equal([CommandIds.FileSave], Editor.Rows.Select(r => r.Id));

        Editor.SearchText = "ctrl+shift";
        Assert.All(Editor.Rows, r => Assert.Contains("Ctrl+Shift", r.ShortcutText, StringComparison.Ordinal));
        Editor.SearchText = "changed"; // the marker of a changed shortcut, and the name of Show What Changed
        Assert.Equal([CommandIds.FileSave, CommandIds.ViewShowWhatChanged], Editor.Rows.Select(r => r.Id));
        Editor.SearchText = "";
        Assert.Equal(_t.App.Commands.Commands.Count, Editor.Rows.Count);
    }

    [Fact]
    public async Task A_change_of_the_file_from_outside_is_followed()
    {
        _settings.Store.StartWatching();
        _settings.WriteFile("""{"keyboard":{"shortcuts":{"file.save":"Ctrl+J"}}}""");
        await SettingsHarness.WaitUntilAsync(() => Shortcut(CommandIds.FileSave) == "Ctrl+J" && Row(CommandIds.FileSave).ShortcutText == "Ctrl+J", "the new shortcut");
    }
}
