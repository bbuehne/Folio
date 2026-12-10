using System.Text;
using Folio.Core.Documents;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Change Line Endings, Save/Reopen with Encoding, the word count and their commands (folio-7aq.16, ADR 0220-0222).
/// Every case that writes goes through the real <see cref="DocumentFile"/> so the saved bytes are checked, not assumed.
/// </summary>
public sealed class EncodingAndLineEndingTests
{
    private static async Task<DocumentTabViewModel> OpenAsync(string path, FakeDialogs dialogs)
    {
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        return new DocumentTabViewModel(load.Document!, dialogs);
    }

    // ---- Change Line Endings ---------------------------------------------------------------------

    [Fact]
    public async Task Change_line_endings_asks_converts_every_ending_marks_dirty_and_saves_exact_bytes()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "one\r\ntwo\r\nthree\r\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);
        dialogs.ChoiceAnswers.Enqueue("lf");

        Assert.True(await tab.ChangeLineEndingsAsync());

        ChoiceRequest request = Assert.Single(dialogs.Choices);
        Assert.Equal(["lf", "crlf"], request.Options.Select(o => o.Id));
        Assert.Contains("CRLF", request.Message, StringComparison.Ordinal);
        Assert.Equal([DocumentChangeCause.LineEndingsChanged], causes);
        Assert.Equal("one\ntwo\nthree\n", tab.Document.Text);
        Assert.Equal("LF", tab.LineEndingDisplay);
        Assert.True(tab.IsDirty);
        Assert.Equal("one\r\ntwo\r\nthree\r\n", await File.ReadAllTextAsync(path, Ct)); // nothing written until Save

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal("one\ntwo\nthree\n"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Converting_back_to_the_original_style_makes_a_uniform_file_clean_again()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "one\r\ntwo");
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());

        Assert.True(await tab.ChangeLineEndingsAsync(LineEnding.Lf));
        Assert.True(tab.IsDirty);
        Assert.True(await tab.ChangeLineEndingsAsync(LineEnding.CrLf));

        Assert.False(tab.IsDirty);
        Assert.Equal("CRLF", tab.LineEndingDisplay);
    }

    [Fact]
    public async Task A_file_already_in_the_chosen_style_is_left_alone()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenAsync(dir.Write("a.md", "one\ntwo\n"), new FakeDialogs());
        var raised = 0;
        tab.DocumentChanged += (_, _) => raised++;

        Assert.False(await tab.ChangeLineEndingsAsync(LineEnding.Lf));

        Assert.Equal(0, raised);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Cancelling_the_picker_changes_nothing()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(dir.Write("a.md", "a\r\nb"), dialogs);
        dialogs.ChoiceAnswers.Enqueue(null);

        Assert.False(await tab.ChangeLineEndingsAsync());

        Assert.False(tab.IsDirty);
        Assert.Equal("a\r\nb", tab.Document.Text);
    }

    [Fact]
    public async Task Mixed_line_endings_are_converted_only_after_the_user_confirms_and_Revert_brings_them_back()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "mixed-line-endings.md");
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        Assert.Equal("Mixed", tab.LineEndingDisplay);

        dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.ChangeLineEndingsAsync(LineEnding.Lf));
        Assert.False(tab.IsDirty);
        Assert.Equal("Mixed", tab.LineEndingDisplay);
        ConfirmRequest asked = Assert.Single(dialogs.Confirms);
        Assert.Contains("mixed", asked.Message, StringComparison.OrdinalIgnoreCase);

        dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.ChangeLineEndingsAsync(LineEnding.Lf));
        Assert.Equal("LF", tab.LineEndingDisplay);
        Assert.True(tab.IsDirty);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));

        dialogs.ConfirmAnswers.Enqueue(true); // Revert asks because the tab is dirty
        Assert.True(await tab.RevertAsync(Ct));
        Assert.Equal("Mixed", tab.LineEndingDisplay);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Save_without_using_the_command_keeps_a_mixed_file_byte_for_byte()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "mixed-line-endings.md");
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());

        tab.ApplyEdits([TextEdit.Insert(1, 1, "x")]);
        Assert.True(await tab.SaveAsync(Ct));

        byte[] saved = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(original.Length + 1, saved.Length);
        Assert.Equal(original, saved[1..]);
    }

    [Fact]
    public async Task Line_endings_cannot_be_changed_on_a_read_only_document_or_to_CR()
    {
        using var dir = new TempDir();
        string path = dir.Write("bad.md", [.. "日本 "u8, 0xFF, .. "\r\n"u8]);
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());
        Assert.True(tab.IsReadOnly);
        Assert.False(tab.CanChangeLineEndings);

        Assert.False(await tab.ChangeLineEndingsAsync(LineEnding.Lf));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => tab.ChangeLineEndingsAsync(LineEnding.Cr));
    }

    [Fact]
    public async Task A_document_without_line_breaks_only_changes_the_ending_for_new_lines_and_is_not_dirty()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenAsync(dir.Write("one.md", "single line"), new FakeDialogs());
        Assert.Equal("LF", tab.LineEndingDisplay);

        Assert.True(await tab.ChangeLineEndingsAsync(LineEnding.CrLf));

        Assert.Equal("CRLF", tab.LineEndingDisplay);
        Assert.False(tab.IsDirty); // the file's bytes would be identical
        tab.ApplyEdits([TextEdit.Insert(1, 7, "\nnext")]);
        Assert.Equal("single\r\nnext line", tab.Document.Text);
    }

    // ---- Save with Encoding ----------------------------------------------------------------------

    [Fact]
    public async Task Save_with_encoding_keeps_the_text_marks_dirty_and_the_next_save_writes_the_new_encoding()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "café\r\nok\r\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        dialogs.ChoiceAnswers.Enqueue("utf-16le");

        Assert.True(await tab.SaveWithEncodingAsync());

        ChoiceRequest request = Assert.Single(dialogs.Choices);
        Assert.Contains(request.Options, o => o.Id == "utf-8" && o.Label.Contains("(current)", StringComparison.Ordinal));
        Assert.DoesNotContain(request.Options, o => o.Id.EndsWith("nobom", StringComparison.Ordinal));
        Assert.Equal("café\r\nok\r\n", tab.Document.Text);
        Assert.Equal("UTF-16 LE", tab.EncodingDisplay);
        Assert.True(tab.IsDirty);
        Assert.Equal(Encoding.UTF8.GetBytes("café\r\nok\r\n"), await File.ReadAllBytesAsync(path, Ct));

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("café\r\nok\r\n")], await File.ReadAllBytesAsync(path, Ct));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Save_with_encoding_adds_and_removes_the_BOM_explicitly()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "utf8-bom-lf.md");
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());

        Assert.True(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8));
        Assert.True(tab.IsDirty);
        Assert.True(await tab.SaveAsync(Ct));
        byte[] without = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(original[3..], without);

        Assert.True(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8Bom));
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task Save_with_encoding_refuses_an_encoding_that_cannot_hold_the_text_and_names_the_characters()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "plain\r\n日本 and €\r\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        var raised = 0;
        tab.DocumentChanged += (_, _) => raised++;

        Assert.False(await tab.SaveWithEncodingAsync(DocumentEncoding.Windows1252));

        (string title, string message) = Assert.Single(dialogs.Errors);
        Assert.Contains("Windows-1252", title, StringComparison.Ordinal);
        Assert.Contains("U+65E5", message, StringComparison.Ordinal);
        Assert.Contains("U+672C", message, StringComparison.Ordinal);
        Assert.Contains("line 2, column 1", message, StringComparison.Ordinal);
        Assert.DoesNotContain("U+20AC", message, StringComparison.Ordinal); // the euro sign is in Windows-1252
        Assert.Equal(0, raised);
        Assert.False(tab.IsDirty);
        Assert.Equal("UTF-8", tab.EncodingDisplay);
        Assert.Equal("plain\r\n日本 and €\r\n"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task Choosing_the_current_encoding_does_nothing()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenAsync(dir.Write("a.md", "x\n"), new FakeDialogs());

        Assert.False(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Converting_a_read_only_document_asks_first_then_becomes_editable_and_dirty_with_replacement_characters()
    {
        using var dir = new TempDir();
        byte[] bytes = [.. "日本 "u8, 0xFF, .. "\n"u8];
        string path = dir.Write("bad.md", bytes);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        Assert.True(tab.IsReadOnly);
        Assert.True(tab.CanChangeEncoding);

        dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8Bom));
        Assert.True(tab.IsReadOnly);
        Assert.Contains("U+FFFD", Assert.Single(dialogs.Confirms).Message, StringComparison.Ordinal);

        dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8Bom));

        Assert.False(tab.IsReadOnly);
        Assert.True(tab.IsDirty);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct)); // untouched until the user saves
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("日本 �\n")], await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task Converting_a_read_only_utf8_document_to_utf8_is_still_dirty_so_the_replacement_can_be_saved()
    {
        using var dir = new TempDir();
        string path = dir.Write("bad.md", [.. "日本 "u8, 0xFF, .. "\n"u8]);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        dialogs.ConfirmAnswers.Enqueue(true);

        Assert.True(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8));

        Assert.True(tab.IsDirty);
        Assert.True(tab.IsBaselineUnknown);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Save_with_encoding_is_not_available_for_a_file_with_the_read_only_attribute()
    {
        using var dir = new TempDir();
        string path = dir.Write("ro.md", "x\n");
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());
        File.SetAttributes(path, FileAttributes.ReadOnly);
        await tab.RefreshFileAttributesAsync();

        Assert.False(tab.CanChangeEncoding);
        Assert.False(tab.CanChangeLineEndings);
        Assert.True(tab.CanReopenWithEncoding);
        Assert.False(await tab.SaveWithEncodingAsync(DocumentEncoding.Utf8Bom));
    }

    // ---- Reopen with Encoding --------------------------------------------------------------------

    [Fact]
    public async Task Reopen_with_encoding_rereads_the_bytes_and_a_wrongly_guessed_file_can_be_saved_unchanged()
    {
        using var dir = new TempDir();
        byte[] bytes = [.. "caf"u8, 0xC3, 0xA9, .. "\n"u8]; // "café" in UTF-8
        string path = dir.Write("a.md", bytes);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        dialogs.ChoiceAnswers.Enqueue("windows-1252");
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        Assert.True(await tab.ReopenWithEncodingAsync());

        ChoiceRequest request = Assert.Single(dialogs.Choices);
        Assert.Equal(["utf-8", "utf-16le", "utf-16be", "utf-32le", "utf-32be", "windows-1252"], request.Options.Select(o => o.Id));
        Assert.Contains("(current)", request.Options[0].Label, StringComparison.Ordinal);
        Assert.Equal([DocumentChangeCause.Reopened], causes);
        Assert.Equal("cafÃ©\n", tab.Document.Text);
        Assert.Equal("Windows-1252", tab.EncodingDisplay);
        Assert.False(tab.IsDirty); // a re-decode is not an edit
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));

        tab.ApplyEdits([TextEdit.Insert(1, 1, "x")]);
        Assert.True(await tab.SaveAsync(Ct));
        byte[] expected = [(byte)'x', .. bytes];
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, Ct)); // the original bytes survive the edit
    }

    [Fact]
    public async Task Reopen_with_encoding_asks_before_discarding_unsaved_changes()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "abc\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        tab.ApplyEdits([TextEdit.Insert(1, 1, "typed ")]);

        dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252));
        Assert.Equal("typed abc\n", tab.Document.Text);

        dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252));
        Assert.Equal("abc\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Reopening_as_an_encoding_that_makes_the_file_look_binary_is_refused_and_the_tab_is_unchanged()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "utf16le-bom-lf.md");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        string before = tab.Document.Text;

        Assert.False(await tab.ReopenWithEncodingAsync(TextEncodingKind.Utf8));

        (string title, string message) = Assert.Single(dialogs.Errors);
        Assert.Contains("UTF-8", title, StringComparison.Ordinal);
        Assert.Contains("binary", message, StringComparison.Ordinal);
        Assert.Equal(before, tab.Document.Text);
        Assert.Equal("UTF-16 LE", tab.EncodingDisplay);
    }

    [Fact]
    public async Task Reopening_as_an_encoding_that_cannot_decode_the_bytes_opens_a_read_only_view()
    {
        using var dir = new TempDir();
        string path = dir.Write("latin.md", [.. "caf"u8, 0xE9, .. "\n"u8]);
        DocumentTabViewModel tab = await OpenAsync(path, new FakeDialogs());
        Assert.Equal("Windows-1252", tab.EncodingDisplay);

        Assert.True(await tab.ReopenWithEncodingAsync(TextEncodingKind.Utf8));

        Assert.True(tab.IsReadOnly);
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, tab.ReadOnlyReason);
        Assert.Contains('�', tab.Document.Text);
        Assert.False(tab.CanSave);
        Assert.True(await tab.ReopenWithEncodingAsync(TextEncodingKind.Windows1252)); // and back
        Assert.False(tab.IsReadOnly);
    }

    [Fact]
    public void An_untitled_tab_cannot_reopen_with_an_encoding_but_can_choose_one_for_its_first_save()
    {
        DocumentTabViewModel tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());

        Assert.False(tab.CanReopenWithEncoding);
        Assert.True(tab.CanChangeEncoding);
        Assert.True(tab.CanChangeLineEndings);
    }

    [Fact]
    public async Task Change_encoding_offers_save_and_reopen_and_runs_the_one_chosen()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenAsync(path, dialogs);
        dialogs.ChoiceAnswers.Enqueue("save");
        dialogs.ChoiceAnswers.Enqueue("utf-8-bom");

        Assert.True(await tab.ChangeEncodingAsync());

        Assert.Equal(["save", "reopen"], dialogs.Choices[0].Options.Select(o => o.Id));
        Assert.Equal("UTF-8 with BOM", tab.EncodingDisplay);

        dialogs.ConfirmAnswers.Enqueue(true);
        dialogs.ChoiceAnswers.Enqueue("reopen");
        dialogs.ChoiceAnswers.Enqueue("utf-8");
        Assert.True(await tab.ChangeEncodingAsync());
        Assert.Equal("UTF-8", tab.EncodingDisplay);

        dialogs.ChoiceAnswers.Enqueue(null);
        Assert.False(await tab.ChangeEncodingAsync());
    }

    // ---- Hot exit and restore --------------------------------------------------------------------

    [Fact]
    public async Task A_restored_buffer_with_only_a_changed_encoding_or_line_ending_is_dirty_and_keeps_both()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "utf8-bom-crlf.md");
        DocumentLoadResult disk = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        TextDocument changed = disk.Document!.WithLineEndings(LineEnding.Lf).ConvertEncoding(DocumentEncoding.Utf16BeBom);

        var tab = DocumentTabViewModel.CreateRestored(changed, disk.Document, new FakeDialogs(), id: null, untitledNumber: null, Documents.ViewMode.Raw);

        Assert.True(tab.IsDirty);
        Assert.Equal("UTF-16 BE", tab.EncodingDisplay);
        Assert.Equal("LF", tab.LineEndingDisplay);
    }

    // ---- Word count ------------------------------------------------------------------------------

    [Fact]
    public async Task Word_count_is_known_at_once_for_a_normal_document_and_follows_edits()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenAsync(dir.Write("a.md", "# Title\n\nsome words here\n"), new FakeDialogs());
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal(4, tab.WordCount);
        Assert.Equal("4 words", tab.WordCountDisplay);

        tab.ApplyEdits([TextEdit.Insert(3, 1, "many ")]);

        Assert.Equal(5, tab.WordCount);
        Assert.Contains(nameof(DocumentTabViewModel.WordCountDisplay), changed);
        tab.ApplyEdits([new TextEdit(1, 1, 4, 1, "")]);
        Assert.Equal(0, tab.WordCount);
        Assert.Equal("0 words", tab.WordCountDisplay);
        tab.ApplyEdits([TextEdit.Insert(1, 1, "one")]);
        Assert.Equal("1 word", tab.WordCountDisplay);
    }

    [Fact]
    public async Task Word_count_of_a_large_document_is_published_after_a_pause_off_the_edit_path()
    {
        using var dir = new TempDir();
        string text = string.Concat(Enumerable.Repeat("alpha beta gamma delta\n", (DocumentTabViewModel.SyncWordCountChars / 23) + 100));
        DocumentTabViewModel tab = await OpenAsync(dir.Write("big.md", text), new FakeDialogs());
        tab.WordCountDebounce = TimeSpan.Zero;
        await tab.WordCountSettled;
        int expected = ((DocumentTabViewModel.SyncWordCountChars / 23) + 100) * 4;
        Assert.True(text.Length > DocumentTabViewModel.SyncWordCountChars);

        tab.ApplyEdits([TextEdit.Insert(1, 1, "extra ")]);
        await tab.WordCountSettled;

        Assert.Equal(expected + 1, tab.WordCount);
    }

    [Fact]
    public async Task Word_count_of_a_large_document_keeps_the_previous_figure_until_the_debounce_ends()
    {
        using var dir = new TempDir();
        string text = string.Concat(Enumerable.Repeat("alpha beta gamma delta\n", (DocumentTabViewModel.SyncWordCountChars / 23) + 100));
        DocumentTabViewModel tab = await OpenAsync(dir.Write("big.md", text), new FakeDialogs());
        tab.WordCountDebounce = TimeSpan.FromMinutes(5);
        int? before = tab.WordCount;

        tab.ApplyEdits([TextEdit.Insert(1, 1, "extra ")]);
        tab.ApplyEdits([TextEdit.Insert(1, 1, "more ")]);

        Assert.Equal(before, tab.WordCount); // still waiting; typing never blocks on counting
        Assert.False(tab.WordCountSettled.IsCompleted);
    }

    // ---- Commands --------------------------------------------------------------------------------

    private static bool Enabled(TestApp t, string id)
    {
        Assert.True(t.App.Commands.TryGet(id, out FolioCommand? command), $"{id} is not registered");
        return command!.IsEnabled;
    }

    [Fact]
    public async Task Commands_are_registered_enabled_with_an_active_tab_and_run_with_an_argument_without_a_dialog()
    {
        using var t = new TestApp();
        string[] ids =
        [
            CommandIds.EncodingChange, CommandIds.EncodingSaveWith, CommandIds.EncodingReopenWith,
            CommandIds.LineEndingChange, CommandIds.LineEndingLf, CommandIds.LineEndingCrLf,
        ];
        Assert.All(ids, id => Assert.False(Enabled(t, id), id + " should need a tab"));

        string path = t.Temp.Write("doc.md", "a\r\nb\r\n");
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(path, Ct);
        t.App.Commands.NotifyAllEnabledChanged();
        Assert.All(ids, id => Assert.True(Enabled(t, id), id + " should be enabled"));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.LineEndingChange, "lf", Ct));
        Assert.Equal("LF", window.ActiveTab!.LineEndingDisplay);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.LineEndingCrLf, null, Ct));
        Assert.Equal("CRLF", window.ActiveTab.LineEndingDisplay);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.EncodingSaveWith, "utf-8-bom", Ct));
        Assert.Equal("UTF-8 with BOM", window.ActiveTab.EncodingDisplay);
        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.LineEndingLf, null, Ct));
        Assert.Empty(t.Dialogs.Choices);
    }

    [Fact]
    public async Task Commands_reject_arguments_that_are_not_encoding_ids_or_line_ending_names()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "x\n"), Ct);

        await Assert.ThrowsAsync<ArgumentException>(() => t.App.Commands.ExecuteAsync(CommandIds.EncodingSaveWith, "ebcdic", Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => t.App.Commands.ExecuteAsync(CommandIds.EncodingReopenWith, "ebcdic", Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => t.App.Commands.ExecuteAsync(CommandIds.LineEndingChange, "cr", Ct));
    }

    [Fact]
    public async Task Change_line_endings_command_without_an_argument_uses_the_picker()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        await window.OpenDocumentAsync(t.Temp.Write("doc.md", "a\nb\n"), Ct);
        t.Dialogs.ChoiceAnswers.Enqueue("crlf");

        await t.App.Commands.ExecuteAsync(CommandIds.LineEndingChange, null, Ct);

        Assert.Equal("a\r\nb\r\n", window.ActiveTab!.Document.Text);
        Assert.Equal("Change Line Endings", Assert.Single(t.Dialogs.Choices).Title);
    }
}
