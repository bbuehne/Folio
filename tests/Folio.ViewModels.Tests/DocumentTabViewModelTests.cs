using Folio.Core;
using Folio.Core.Documents;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

public sealed class DocumentTabViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private static async Task<DocumentTabViewModel> OpenTabAsync(string path, FakeDialogs dialogs)
    {
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        return new DocumentTabViewModel(load.Document!, dialogs);
    }

    private static TextEdit Insert(string text) => TextEdit.Insert(1, 1, text);

    // ---- read-only attribute (folio-72m.21, ADR 0180) ----

    [Fact]
    public async Task File_read_only_attribute_makes_the_tab_read_only_with_a_reason_but_keeps_Save_As()
    {
        using var dir = new TempDir();
        string path = dir.Write("ro.md", "original\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(tab.IsReadOnly);
        Assert.True(tab.CanSave);

        File.SetAttributes(path, FileAttributes.ReadOnly);
        await tab.RefreshFileAttributesAsync();

        Assert.True(tab.IsReadOnly);
        Assert.True(tab.IsReadOnlyFile);
        Assert.Equal(ReadOnlyReason.None, tab.ReadOnlyReason); // the text is fine; the file is what is locked
        Assert.Contains(SystemWords.IsMac ? "Get Info, Sharing & Permissions" : "read-only attribute", tab.ReadOnlyMessage);
        Assert.False(tab.CanSave);
        Assert.True(tab.CanSaveAs);
        Assert.Contains(nameof(DocumentTabViewModel.IsReadOnly), changed);
        Assert.Contains(nameof(DocumentTabViewModel.ReadOnlyMessage), changed);
        Assert.False(await tab.SaveAsync(Ct));

        File.SetAttributes(path, FileAttributes.Normal);
        await tab.RefreshFileAttributesAsync();

        Assert.False(tab.IsReadOnly);
        Assert.Null(tab.ReadOnlyMessage);
        Assert.True(tab.CanSave);
    }

    [Fact]
    public async Task A_file_locked_in_Finder_makes_the_tab_read_only_and_says_so_until_it_is_unlocked()
    {
        using var dir = new TempDir();
        string path = dir.Write("locked.md", "original\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        var changed = new List<string?>();
        FileProtection now = FileProtection.ReadOnly;
        tab.AttributeReader = _ => now;
        await tab.RefreshFileAttributesAsync();
        Assert.DoesNotContain("locked", tab.ReadOnlyMessage);

        now = FileProtection.Locked;
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnlyFile);
        Assert.Contains("Clear Locked in Finder", tab.ReadOnlyMessage);
        Assert.Contains(nameof(DocumentTabViewModel.ReadOnlyMessage), changed);
        Assert.DoesNotContain(nameof(DocumentTabViewModel.IsReadOnly), changed); // it was read-only before
        Assert.False(tab.CanSave);
        Assert.True(tab.CanSaveAs);

        now = FileProtection.None;
        await tab.RefreshFileAttributesAsync();
        Assert.False(tab.IsReadOnly);
        Assert.Null(tab.ReadOnlyMessage);
    }

    [Fact]
    public async Task Looking_again_never_puts_a_second_read_beside_one_that_hangs_and_looks_once_more_after_it()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenTabAsync(dir.Write("a.md", "x\n"), new FakeDialogs());
        using var release = new ManualResetEventSlim();
        int reads = 0;
        tab.AttributeReader = _ =>
        {
            if (Interlocked.Increment(ref reads) > 1) return FileProtection.Locked; // locked while the first read hung
            release.Wait(Ct);
            return FileProtection.None;
        };
        Task first = tab.RefreshFileAttributesAsync();
        for (int i = 0; i < 20; i++) tab.NoteFileMayHaveChanged();
        Assert.False(first.IsCompleted);

        release.Set();
        await first.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Equal(2, reads);
        Assert.True(tab.IsReadOnlyFile);
    }

    [Fact]
    public async Task A_read_that_hangs_on_the_old_path_neither_answers_for_the_new_one_nor_keeps_it_from_being_read()
    {
        using var dir = new TempDir();
        string old = dir.Write("a.md", "x\n");
        string moved = dir.Write("b.md", "x\n");
        DocumentTabViewModel tab = await OpenTabAsync(old, new FakeDialogs());
        using var release = new ManualResetEventSlim();
        var readNew = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.AttributeReader = path =>
        {
            if (path != old)
            {
                readNew.TrySetResult();
                return FileProtection.None;
            }

            release.Wait(Ct);
            return FileProtection.Locked;
        };
        Task first = tab.RefreshFileAttributesAsync();
        tab.FollowMove(moved);
        tab.NoteFileMayHaveChanged();
        await readNew.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        release.Set();
        await first.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.False(tab.IsReadOnlyFile);
    }

    [Fact]
    public async Task A_read_from_before_a_save_does_not_make_the_saved_file_read_only()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenTabAsync(dir.Write("a.md", "x\n"), new FakeDialogs());
        tab.ApplyEdits([Insert("A")]);
        using var release = new ManualResetEventSlim();
        tab.AttributeReader = _ =>
        {
            release.Wait(Ct);
            return FileProtection.Locked;
        };
        Task before = tab.RefreshFileAttributesAsync();
        Assert.True(await tab.SaveAsync(Ct));

        release.Set();
        await before.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.False(tab.IsReadOnlyFile);
    }

    [Theory]
    [InlineData(FileProtection.ReadOnly)]
    [InlineData(FileProtection.Locked)]
    public async Task A_file_protected_and_freed_again_while_the_tab_has_edits_keeps_them_and_Save_As_works(FileProtection protection)
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(dir.Write("a.md", "x\n"), dialogs);
        tab.ApplyEdits([Insert("A")]);
        string text = tab.Document.Text;

        tab.AttributeReader = _ => protection;
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        Assert.False(tab.CanSave);
        Assert.True(tab.CanSaveAs);

        tab.AttributeReader = _ => FileProtection.None;
        await tab.RefreshFileAttributesAsync();
        Assert.False(tab.IsReadOnly);
        Assert.True(tab.CanSave);

        tab.AttributeReader = _ => protection;
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsDirty);
        Assert.Equal(text, tab.Document.Text);
        string copy = dir.File("copy.md");
        dialogs.SaveAsAnswers.Enqueue(copy);
        Assert.True(await tab.SaveAsAsync(Ct));
        Assert.Equal(text, await File.ReadAllTextAsync(copy, Ct));
        Assert.False(tab.IsReadOnly);
    }

    [Fact]
    public async Task Save_As_from_a_file_with_the_read_only_attribute_writes_the_copy_and_clears_the_state()
    {
        using var dir = new TempDir();
        string path = dir.Write("ro.md", "original\n");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);
        string copy = dir.File("copy.md");
        dialogs.SaveAsAnswers.Enqueue(copy);

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.Equal("original\n", await File.ReadAllTextAsync(copy, Ct));
        Assert.Equal("original\n", await File.ReadAllTextAsync(path, Ct));
        Assert.False(tab.IsReadOnly);
        Assert.Equal(copy, tab.FilePath);
    }

    [Fact]
    public async Task Revert_picks_up_a_changed_read_only_attribute()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        File.SetAttributes(path, FileAttributes.ReadOnly);

        Assert.True(await tab.RevertAsync(Ct));

        Assert.True(tab.IsReadOnly);
    }

    [Fact]
    public async Task An_older_attribute_read_that_finishes_last_does_not_undo_a_newer_one()
    {
        // folio-hks: the tab became active (a read starts), then the file was made read-only and read again; the first read,
        // which saw the file writable, finishes last. Its stale answer must not clear the read-only state.
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        var olderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseOlder = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.AttributeReader = _ =>
        {
            olderStarted.SetResult();
            releaseOlder.Task.Wait(TestContext.Current.CancellationToken);
            return FileProtection.None; // what the file was when this read looked
        };
        Task older = tab.RefreshFileAttributesAsync();
        await olderStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        tab.AttributeReader = _ => FileProtection.ReadOnly; // the attribute is set now
        await tab.RefreshFileAttributesAsync();
        Assert.True(tab.IsReadOnly);

        releaseOlder.SetResult();
        await older.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.True(tab.IsReadOnly);
        Assert.True(tab.IsReadOnlyFile);
    }

    [Fact]
    public async Task An_overtaken_attribute_read_ends_only_when_the_newest_one_has_set_the_state()
    {
        // Whoever waits for a read (Revert, for one) goes on with the state it left. A newer read that nobody waits for, as when
        // the tab becomes active, must not make it return early.
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        var releaseOlder = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseNewer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.AttributeReader = _ =>
        {
            releaseOlder.Task.Wait(TestContext.Current.CancellationToken);
            return FileProtection.ReadOnly;
        };
        Task older = tab.RefreshFileAttributesAsync();
        tab.AttributeReader = _ =>
        {
            releaseNewer.Task.Wait(TestContext.Current.CancellationToken);
            return FileProtection.ReadOnly;
        };
        Task newer = tab.RefreshFileAttributesAsync();

        releaseOlder.SetResult();
        await Task.WhenAny(older, Task.Delay(TimeSpan.FromMilliseconds(300), Ct));
        Assert.False(older.IsCompleted);

        releaseNewer.SetResult();
        await older.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.True(tab.IsReadOnly);
        await newer.WaitAsync(TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task Content_read_only_still_blocks_Save_As_and_the_attribute_does_not_hide_it()
    {
        using var dir = new TempDir();
        string path = dir.Write("bad.txt", [.. "caf"u8, 0xC3, 0xA9, 0x20, 0xFF, 0x20, .. "ok"u8]);
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, tab.ReadOnlyReason);

        File.SetAttributes(path, FileAttributes.ReadOnly);
        await tab.RefreshFileAttributesAsync();

        Assert.False(tab.CanSaveAs);
        Assert.Contains("cannot read as text", tab.ReadOnlyMessage);
    }

    // ---- identity, derived display properties ----

    [Fact]
    public void Untitled_tab_has_numbered_title_and_is_clean_markdown()
    {
        var tab = DocumentTabViewModel.CreateUntitled(3, new FakeDialogs());

        Assert.Equal("Untitled-3", tab.Title);
        Assert.Null(tab.FilePath);
        Assert.True(tab.IsUntitled);
        Assert.False(tab.IsDirty);
        Assert.Equal(FormatKind.Markdown, tab.Format.Kind);
        Assert.Equal("UTF-8", tab.EncodingDisplay);
        Assert.Equal("LF", tab.LineEndingDisplay);
    }

    [Fact]
    public async Task File_tab_shows_encoding_and_line_ending_of_the_file()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();

        DocumentTabViewModel bomCrlf = await OpenTabAsync(dir.CopyFixture("encoding", "utf8-bom-crlf.md"), dialogs);
        Assert.Equal("UTF-8 with BOM", bomCrlf.EncodingDisplay);
        Assert.Equal("CRLF", bomCrlf.LineEndingDisplay);
        Assert.Equal("utf8-bom-crlf.md", bomCrlf.Title);
        Assert.False(bomCrlf.IsDirty);

        DocumentTabViewModel mixed = await OpenTabAsync(dir.CopyFixture("encoding", "mixed-line-endings.md"), dialogs);
        Assert.Equal("Mixed", mixed.LineEndingDisplay);

        DocumentTabViewModel utf16 = await OpenTabAsync(dir.CopyFixture("encoding", "utf16le-bom-lf.md"), dialogs);
        Assert.Equal("UTF-16 LE", utf16.EncodingDisplay);
        Assert.Equal("LF", utf16.LineEndingDisplay);
    }

    [Fact]
    public void Constructor_rejects_untitled_document_without_number_and_unavailable_view_mode()
    {
        TextDocument empty = TextDocument.Create(string.Empty, DocumentEncoding.Utf8, LineEnding.Lf);
        Assert.Throws<ArgumentException>(() => new DocumentTabViewModel(empty, new FakeDialogs()));

        var disk = new DiskState(@"C:\x\a.txt", "00", 0, DateTime.UtcNow);
        TextDocument txt = TextDocument.Create(string.Empty, DocumentEncoding.Utf8, LineEnding.Lf, disk);
        Assert.Throws<ArgumentException>(() => new DocumentTabViewModel(txt, new FakeDialogs(), viewMode: ViewMode.Rendered));
    }

    // ---- dirty tracking ----

    [Fact]
    public void Edit_makes_the_tab_dirty_and_editing_back_to_the_original_makes_it_clean()
    {
        var tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());

        tab.ApplyEdits([Insert("hello")]);
        Assert.True(tab.IsDirty);
        Assert.Equal("hello", tab.Document.Text);

        // Undo: delete what was typed.
        tab.ApplyEdits([new TextEdit(1, 1, 1, 6, string.Empty)]);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task File_tab_dirty_is_relative_to_the_loaded_text_not_to_edit_count()
    {
        using var dir = new TempDir();
        DocumentTabViewModel tab = await OpenTabAsync(dir.CopyFixture("encoding", "utf8-nobom-lf.md"), new FakeDialogs());
        string original = tab.Document.Text;

        tab.ApplyEdits([Insert("A")]);
        tab.ApplyEdits([Insert("B")]);
        Assert.True(tab.IsDirty);

        tab.ApplyEdits([new TextEdit(1, 1, 1, 3, string.Empty)]);
        Assert.False(tab.IsDirty);
        Assert.Equal(original, tab.Document.Text);
    }

    [Fact]
    public void ApplyEdits_raises_property_changes_only_for_what_changed_and_the_document_event()
    {
        var tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        tab.ApplyEdits([Insert("a")]);
        Assert.Contains(nameof(DocumentTabViewModel.IsDirty), changed);
        Assert.Contains(nameof(DocumentTabViewModel.Document), changed);

        changed.Clear();
        tab.ApplyEdits([Insert("b")]);
        Assert.DoesNotContain(nameof(DocumentTabViewModel.IsDirty), changed);
        Assert.Contains(nameof(DocumentTabViewModel.Document), changed);
        Assert.Equal([DocumentChangeCause.Edited, DocumentChangeCause.Edited], causes);

        // An empty batch is not a change.
        changed.Clear();
        tab.ApplyEdits([]);
        Assert.Empty(changed);
    }

    [Fact]
    public void Line_ending_display_with_no_line_break_shows_the_ending_inserted_breaks_will_use()
    {
        var disk = new DiskState(@"C:\x\a.md", "00", 4, DateTime.UtcNow);
        var tab = new DocumentTabViewModel(TextDocument.Create("a\r\nb", DocumentEncoding.Utf8, LineEnding.CrLf, disk), new FakeDialogs());
        Assert.Equal("CRLF", tab.LineEndingDisplay);

        tab.ApplyEdits([new TextEdit(1, 2, 2, 1, string.Empty)]); // join the two lines
        Assert.Equal("ab", tab.Document.Text);
        Assert.Equal("CRLF", tab.LineEndingDisplay);
        Assert.True(tab.IsDirty);
    }

    // ---- read-only (ADR 0016) ----

    [Fact]
    public async Task Read_only_document_rejects_edits_and_cannot_be_saved()
    {
        using var dir = new TempDir();
        // Valid UTF-8 multi-byte sequence plus a stray 0xFF: opens read-only (ADR 0034).
        string path = dir.Write("bad.txt", [.. "caf"u8, 0xC3, 0xA9, 0x20, 0xFF, 0x20, .. "ok"u8]);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);

        Assert.True(tab.IsReadOnly);
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, tab.ReadOnlyReason);
        Assert.False(string.IsNullOrEmpty(tab.ReadOnlyMessage));
        Assert.False(tab.CanSave);
        Assert.False(tab.CanSaveAs);
        Assert.Throws<InvalidOperationException>(() => tab.ApplyEdits([Insert("x")]));
        Assert.False(await tab.SaveAsync(Ct));
        Assert.False(await tab.SaveAsAsync(Ct));
        Assert.Empty(dialogs.SaveRequests);
    }

    // ---- view modes (SPEC 4, 5.2) ----

    [Theory]
    [InlineData("a.md", true)]
    [InlineData("a.markdown", true)]
    [InlineData("a.HTML", true)]
    [InlineData("a.tex", true)] // the compiled PDF (ADR 0201, 0203); ADR 0200 had made LaTeX text-only
    [InlineData("a.csv", true)]
    [InlineData("a.log", true)]
    [InlineData("a.ipynb", true)]
    [InlineData("a.JSONL", true)]
    [InlineData("a.txt", false)]
    [InlineData("a.json", false)]
    [InlineData("a.unknownext", false)]
    [InlineData("noext", false)]
    public void Format_offers_rendered_views_only_for_formats_that_have_one(string name, bool rendered)
    {
        FormatInfo info = FormatInfo.FromPath(name);
        Assert.Equal(rendered, info.HasRenderedView);
        Assert.Equal(rendered ? [ViewMode.Raw, ViewMode.Rendered, ViewMode.Split] : [ViewMode.Raw], info.AvailableViewModes);
    }

    [Fact]
    public async Task Setting_a_view_mode_the_format_does_not_offer_throws_and_valid_modes_notify()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel txt = await OpenTabAsync(dir.Write("a.txt", "hi\n"), dialogs);
        Assert.Throws<InvalidOperationException>(() => txt.ViewMode = ViewMode.Rendered);
        Assert.Equal(ViewMode.Raw, txt.ViewMode);

        DocumentTabViewModel md = await OpenTabAsync(dir.Write("a.md", "# hi\n"), dialogs);
        var changed = new List<string?>();
        md.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        md.ViewMode = ViewMode.Split;
        Assert.Equal(ViewMode.Split, md.ViewMode);
        Assert.Equal([nameof(DocumentTabViewModel.ViewMode)], changed);
    }

    [Fact]
    public async Task Save_as_to_a_format_without_rendered_view_falls_back_to_raw()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(dir.Write("a.md", "# hi\n"), dialogs);
        tab.ViewMode = ViewMode.Split;
        dialogs.SaveAsAnswers.Enqueue(dir.File("a.txt"));

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.Equal("a.txt", tab.Title);
        Assert.Equal(ViewMode.Raw, tab.ViewMode);
        Assert.Equal([ViewMode.Raw], tab.AvailableViewModes);
        Assert.Equal(FormatKind.Text, tab.Format.Kind);
    }

    // ---- save ----

    [Fact]
    public async Task Save_writes_the_edit_and_preserves_bom_and_line_endings()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("encoding", "utf8-bom-crlf.md");
        byte[] before = await File.ReadAllBytesAsync(path, Ct);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        tab.ApplyEdits([Insert("X")]);
        Assert.True(tab.IsDirty);
        Assert.True(await tab.SaveAsync(Ct));

        byte[] expected = [.. Bom, (byte)'X', .. before.AsSpan(3)];
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, Ct));
        Assert.False(tab.IsDirty);
        Assert.Contains(DocumentChangeCause.Saved, causes);
        Assert.Empty(dialogs.Errors);
        Assert.Equal(path, tab.Document.Disk!.Path);
    }

    [Fact]
    public async Task Save_of_a_clean_tab_does_not_rewrite_the_file()
    {
        using var dir = new TempDir();
        string path = dir.Write("clean.md", "text\n");
        DateTime old = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, old);
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal(old, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Save_on_an_untitled_tab_runs_save_as_and_binds_the_tab_to_the_file()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        var tab = DocumentTabViewModel.CreateUntitled(1, dialogs);
        tab.ApplyEdits([Insert("# new\n")]);
        string target = dir.File("saved.md");
        dialogs.SaveAsAnswers.Enqueue(target);
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal("Untitled-1.md", dialogs.SaveRequests.Single().SuggestedFileName);
        Assert.Equal("# new\n", await File.ReadAllTextAsync(target, Ct));
        Assert.Equal(target, tab.FilePath);
        Assert.Equal("saved.md", tab.Title);
        Assert.False(tab.IsUntitled);
        Assert.False(tab.IsDirty);
        Assert.True(tab.CanRevert);
        Assert.Contains(nameof(DocumentTabViewModel.Title), changed);
        Assert.Contains(nameof(DocumentTabViewModel.FilePath), changed);
    }

    [Fact]
    public async Task Cancelled_save_as_keeps_the_untitled_buffer()
    {
        var dialogs = new FakeDialogs();
        var tab = DocumentTabViewModel.CreateUntitled(1, dialogs);
        tab.ApplyEdits([Insert("keep me")]);
        dialogs.SaveAsAnswers.Enqueue(null);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.True(tab.IsUntitled);
        Assert.True(tab.IsDirty);
        Assert.Equal("keep me", tab.Document.Text);
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public async Task Save_failure_keeps_buffer_dirty_state_and_disk_content()
    {
        using var dir = new TempDir();
        string path = dir.Write("ro.md", "original\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("edited ")]);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        bool saved = await tab.SaveAsync(Ct);

        Assert.False(saved);
        Assert.True(tab.IsDirty);
        Assert.Equal("edited original\n", tab.Document.Text);
        Assert.Equal("original\n", await File.ReadAllTextAsync(path, Ct));
        (string title, string message) = Assert.Single(dialogs.Errors);
        Assert.Contains("ro.md", title);
        Assert.Contains("still in Folio", message);
        Assert.False(tab.IsBusy);
    }

    [Fact]
    public async Task Save_that_cannot_encode_the_text_writes_nothing_and_reports_the_position()
    {
        using var dir = new TempDir();
        // 0xE9 alone is invalid UTF-8 with no valid multi-byte sequence: opens as editable Windows-1252.
        string path = dir.Write("latin.txt", [(byte)'a', 0xE9, (byte)'\n']);
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        Assert.Equal("Windows-1252", tab.EncodingDisplay);
        Assert.False(tab.IsReadOnly);

        tab.ApplyEdits([Insert("中")]);
        Assert.False(await tab.SaveAsync(Ct));

        Assert.Equal<byte[]>([(byte)'a', 0xE9, (byte)'\n'], await File.ReadAllBytesAsync(path, Ct));
        Assert.True(tab.IsDirty);
        (_, string message) = Assert.Single(dialogs.Errors);
        Assert.Contains("line 1, column 1", message);
    }

    [Fact]
    public async Task Failed_save_as_keeps_the_old_identity()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "one\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("x")]);
        string folder = dir.File("folder");
        Directory.CreateDirectory(folder);
        dialogs.SaveAsAnswers.Enqueue(folder); // Saving onto a directory fails.

        Assert.False(await tab.SaveAsAsync(Ct));

        Assert.Equal(path, tab.FilePath);
        Assert.Equal("a.md", tab.Title);
        Assert.True(tab.IsDirty);
        Assert.Single(dialogs.Errors);
    }

    [Fact]
    public async Task Save_as_suggests_the_current_name_and_folder()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "one\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        dialogs.SaveAsAnswers.Enqueue(null);

        await tab.SaveAsAsync(Ct);

        SaveFileRequest request = dialogs.SaveRequests.Single();
        Assert.Equal("a.md", request.SuggestedFileName);
        Assert.Equal(dir.Path, request.InitialDirectory);
        Assert.Equal("Markdown", request.Filters[0].Name);
    }

    // ---- externally changed marker ----

    [Fact]
    public void Externally_changed_marker_notifies_and_is_plain_state()
    {
        var tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tab.IsExternallyChanged = true;
        tab.IsExternallyChanged = true;

        Assert.True(tab.IsExternallyChanged);
        // Setting the flag twice notifies once. AutosaveBlock is derived from it (ADR 0160), so it is announced too.
        Assert.Equal([nameof(DocumentTabViewModel.IsExternallyChanged), nameof(DocumentTabViewModel.AutosaveBlock)], changed);
    }

    [Fact]
    public async Task Saving_an_externally_changed_tab_asks_before_overwriting()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "one\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("mine ")]);
        tab.IsExternallyChanged = true;

        dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Equal("one\n", await File.ReadAllTextAsync(path, Ct));
        Assert.True(tab.IsDirty);
        Assert.True(tab.IsExternallyChanged);

        dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal("mine one\n", await File.ReadAllTextAsync(path, Ct));
        Assert.False(tab.IsDirty);
        Assert.False(tab.IsExternallyChanged);
    }

    // ---- revert ----

    [Fact]
    public async Task Revert_discards_edits_after_confirmation_and_reloads_from_disk()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "disk\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("edit ")]);
        tab.IsExternallyChanged = true;
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.RevertAsync(Ct));

        Assert.Equal("disk\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
        Assert.False(tab.IsExternallyChanged);
        Assert.Equal([DocumentChangeCause.Reverted], causes);
    }

    [Fact]
    public async Task Revert_declined_keeps_the_edits()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(dir.Write("a.md", "disk\n"), dialogs);
        tab.ApplyEdits([Insert("edit ")]);
        dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.RevertAsync(Ct));

        Assert.Equal("edit disk\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
    }

    [Fact]
    public async Task Revert_of_a_clean_tab_picks_up_the_new_disk_content_without_asking()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "v1\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        await File.WriteAllTextAsync(path, "v2 from an agent\n", Ct);

        Assert.True(await tab.RevertAsync(Ct));

        Assert.Equal("v2 from an agent\n", tab.Document.Text);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Revert_when_the_file_is_gone_reports_and_keeps_the_buffer()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "disk\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("edit ")]);
        File.Delete(path);
        dialogs.ConfirmAnswers.Enqueue(true);

        Assert.False(await tab.RevertAsync(Ct));

        Assert.Equal("edit disk\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
        Assert.Single(dialogs.Errors);
    }

    [Fact]
    public async Task Revert_of_an_untitled_tab_does_nothing()
    {
        var tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());
        Assert.False(tab.CanRevert);
        Assert.False(await tab.RevertAsync(Ct));
    }

    // ---- close ----

    [Fact]
    public async Task Closing_a_clean_tab_needs_no_prompt()
    {
        var dialogs = new FakeDialogs();
        var tab = DocumentTabViewModel.CreateUntitled(1, dialogs);
        Assert.True(await tab.ConfirmCloseAsync(Ct));
        Assert.Empty(dialogs.UnsavedPrompts);
    }

    [Theory]
    [InlineData(UnsavedChangesChoice.Cancel, false)]
    [InlineData(UnsavedChangesChoice.DontSave, true)]
    public async Task Closing_a_dirty_tab_follows_the_prompt_answer(UnsavedChangesChoice answer, bool mayClose)
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("y")]);
        dialogs.UnsavedAnswers.Enqueue(answer);

        Assert.Equal(mayClose, await tab.ConfirmCloseAsync(Ct));

        UnsavedDocument shown = Assert.Single(Assert.Single(dialogs.UnsavedPrompts));
        Assert.Equal("a.md", shown.Title);
        Assert.Equal(path, shown.FilePath);
        Assert.Equal("x\n", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Closing_with_save_saves_first_and_a_failed_save_blocks_closing()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        tab.ApplyEdits([Insert("y")]);

        dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        Assert.True(await tab.ConfirmCloseAsync(Ct));
        Assert.Equal("yx\n", await File.ReadAllTextAsync(path, Ct));

        tab.ApplyEdits([Insert("z")]);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        Assert.False(await tab.ConfirmCloseAsync(Ct));
        Assert.True(tab.IsDirty);
        Assert.Equal("zyx\n", tab.Document.Text);
    }

    // ---- edits while a save is in flight (folio-72m.19) ----

    /// <summary>Holds a save after it took its snapshot until the test releases it; no sleeps.</summary>
    private sealed class HeldSave
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TextDocument? Snapshot { get; private set; }

        public Task Started => _started.Task;

        public void Release() => _release.SetResult();

        public async Task<SaveResult> WriteAsync(TextDocument snapshot, CancellationToken cancellationToken)
        {
            Snapshot = snapshot;
            _started.SetResult();
            await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await DocumentFile.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
    }

    [Fact]
    public async Task Edit_applied_while_a_save_is_in_flight_keeps_the_tab_dirty_and_is_not_lost()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "base\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        var held = new HeldSave();
        tab.SaveWriter = held.WriteAsync;
        tab.ApplyEdits([Insert("one ")]);

        Task<bool> save = tab.SaveAsync(Ct);
        await held.Started;
        Assert.True(tab.IsBusy);
        Assert.False(tab.CanSave);
        tab.ApplyEdits([Insert("two ")]); // typed while the write is running
        held.Release();
        Assert.True(await save);

        Assert.Equal("two one base\n", tab.Document.Text);   // later edit kept
        Assert.True(tab.IsDirty);                             // differs from what was written
        Assert.Equal("one base\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal("one base\n", held.Snapshot!.Text);
        Assert.NotNull(tab.Document.Disk);                    // bound to the new disk state
        Assert.False(tab.IsBusy);

        // The next save writes the later edit too, and the tab is then clean.
        tab.SaveWriter = null;
        Assert.True(await tab.SaveAsync(Ct));
        Assert.False(tab.IsDirty);
        Assert.Equal("two one base\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Empty(dialogs.Errors);
    }

    [Fact]
    public async Task Undoing_back_to_the_pre_save_text_while_saving_leaves_the_tab_dirty_against_the_saved_baseline()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "base\n");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        var held = new HeldSave();
        tab.SaveWriter = held.WriteAsync;
        tab.ApplyEdits([Insert("one ")]);

        Task<bool> save = tab.SaveAsync(Ct);
        await held.Started;
        tab.ApplyEdits([new TextEdit(1, 1, 1, 5, string.Empty)]); // back to "base\n", which is no longer on disk
        held.Release();
        Assert.True(await save);

        Assert.Equal("base\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
        Assert.Equal("one base\n", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Edit_during_a_failing_save_is_kept_and_the_tab_stays_dirty()
    {
        using var dir = new TempDir();
        string path = dir.Write("a.md", "base\n");
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = await OpenTabAsync(path, dialogs);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.SaveWriter = async (_, _) =>
        {
            started.SetResult();
            await release.Task;
            throw new IOException("disk full");
        };
        tab.ApplyEdits([Insert("one ")]);

        Task<bool> save = tab.SaveAsync(Ct);
        await started.Task;
        tab.ApplyEdits([Insert("two ")]);
        release.SetResult();

        Assert.False(await save);
        Assert.Equal("two one base\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
        Assert.Single(dialogs.Errors);
        Assert.Equal("base\n", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Edit_during_save_as_is_kept_and_the_tab_is_dirty_against_the_new_file()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        DocumentTabViewModel tab = DocumentTabViewModel.CreateUntitled(1, dialogs);
        string target = dir.File("new.md");
        dialogs.SaveAsAnswers.Enqueue(target);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.SaveAsWriter = async (snapshot, path, ct) =>
        {
            started.SetResult();
            await release.Task;
            return await DocumentFile.SaveAsAsync(snapshot, path, overwrite: true, ct);
        };
        tab.ApplyEdits([Insert("one")]);

        Task<bool> save = tab.SaveAsync(Ct);
        await started.Task;
        tab.ApplyEdits([Insert("two")]);
        release.SetResult();

        Assert.True(await save);
        Assert.Equal(target, tab.FilePath);
        Assert.Equal("twoone", tab.Document.Text);
        Assert.True(tab.IsDirty);
        Assert.Equal("one", await File.ReadAllTextAsync(target, Ct));
    }

    [Fact]
    public async Task Tab_tool_tip_is_the_full_path_and_unsaved_document_for_an_untitled_tab()
    {
        using var dir = new TempDir();
        string path = dir.CopyFixture("markdown", "alerts.md");
        DocumentTabViewModel tab = await OpenTabAsync(path, new FakeDialogs());
        Assert.Equal(path, tab.TabToolTip);

        var untitled = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());
        Assert.Equal("Unsaved document", untitled.TabToolTip);
    }

    [Fact]
    public async Task Tab_tool_tip_follows_save_as_and_a_move_and_raises_property_changed()
    {
        using var dir = new TempDir();
        var dialogs = new FakeDialogs();
        var tab = DocumentTabViewModel.CreateUntitled(1, dialogs);
        tab.ApplyEdits([Insert("# new\n")]);
        string target = dir.File("saved.md");
        dialogs.SaveAsAnswers.Enqueue(target);
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal(target, tab.TabToolTip);
        Assert.Contains(nameof(DocumentTabViewModel.TabToolTip), changed);

        string moved = dir.File("moved.md");
        changed.Clear();
        tab.FollowMove(moved);

        Assert.Equal(Path.GetFullPath(moved), tab.TabToolTip);
        Assert.Contains(nameof(DocumentTabViewModel.TabToolTip), changed);
    }
}
