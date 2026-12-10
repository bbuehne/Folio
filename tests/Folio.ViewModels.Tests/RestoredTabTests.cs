using Folio.Core.Documents;
using Folio.ViewModels.Documents;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Tabs recreated by session restore and hot exit (ADR 0100).</summary>
public sealed class RestoredTabTests
{
    [Fact]
    public async Task A_restored_lossily_converted_buffer_does_not_compare_clean_against_the_lossy_file()
    {
        // folio-75j: "Save with Encoding" on a read-only lossy document turns its U+FFFD view into editable text in the same
        // encoding. After hot exit the restored buffer has the same text and encoding as a fresh lossy decode of the file,
        // but saving it writes different bytes; it must stay dirty so the user's conversion is not silently dropped.
        using var dir = new TempDir();
        string path = dir.Write("lossy.txt", [0xEF, 0xBB, 0xBF, (byte)'a', 0xFF, (byte)'\n']);
        TextDocument disk = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        Assert.True(disk.IsReadOnly);
        Assert.True(disk.TryConvertEncoding(disk.Encoding, out TextDocument? converted, out _));
        Assert.False(converted!.IsReadOnly);
        Assert.Equal(disk.Text, converted.Text);

        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestored(converted, disk, new FakeDialogs(), Guid.NewGuid(), null, ViewMode.Raw);

        Assert.True(tab.IsDirty);
    }

    [Fact]
    public void A_restored_untitled_buffer_keeps_its_id_and_number_and_is_dirty()
    {
        var dialogs = new FakeDialogs();
        Guid id = Guid.NewGuid();
        TextDocument text = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);

        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestored(text, null, dialogs, id, 7, ViewMode.Split);

        Assert.Equal(id, tab.Id);
        Assert.Equal(7, tab.UntitledNumber);
        Assert.Equal("Untitled-7", tab.Title);
        Assert.True(tab.IsDirty);
        Assert.False(tab.IsBaselineUnknown); // untitled: the baseline is the empty document
        Assert.Equal(ViewMode.Split, tab.ViewMode);

        tab.ApplyEdits([new TextEdit(1, 1, 1, 6, string.Empty)]);
        Assert.False(tab.IsDirty); // emptied: same as a new untitled tab
    }

    [Fact]
    public void New_tabs_get_fresh_ids_and_file_tabs_have_no_untitled_number()
    {
        var dialogs = new FakeDialogs();
        DocumentTabViewModel a = DocumentTabViewModel.CreateUntitled(1, dialogs);
        DocumentTabViewModel b = DocumentTabViewModel.CreateUntitled(2, dialogs);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(1, a.UntitledNumber);

        TextDocument file = TextDocument.Create("x", DocumentEncoding.Utf8, LineEnding.Lf, new DiskState(@"C:\t\a.txt", new string('0', 64), 1, DateTime.UtcNow));
        Assert.Null(new DocumentTabViewModel(file, dialogs).UntitledNumber);
    }

    [Fact]
    public void A_view_mode_the_format_does_not_offer_falls_back_to_raw()
    {
        TextDocument file = TextDocument.Create("{}", DocumentEncoding.Utf8, LineEnding.Lf, new DiskState(@"C:\t\a.json", new string('0', 64), 2, DateTime.UtcNow));

        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestoredClean(file, new FakeDialogs(), null, ViewMode.Rendered);

        Assert.Equal(ViewMode.Raw, tab.ViewMode);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task A_buffer_with_a_known_baseline_is_dirty_only_while_it_differs_from_the_file()
    {
        using var temp = new TempDir();
        string path = temp.Write("a.md", "disk\n");
        TextDocument disk = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        TextDocument buffer = disk.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]);

        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestored(buffer, disk, new FakeDialogs(), null, null, ViewMode.Raw);

        Assert.True(tab.IsDirty);
        Assert.Null(tab.UntitledNumber);
        tab.ApplyEdits([new TextEdit(1, 1, 1, 2, string.Empty)]);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task A_buffer_with_an_unknown_baseline_stays_dirty_until_it_is_saved()
    {
        using var temp = new TempDir();
        string path = temp.Write("a.md", "changed by an agent\n");
        TextDocument loaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        TextDocument buffer = TextDocument.Create("changed by an agent\n", loaded.Encoding, LineEnding.Lf, loaded.Disk);
        var dialogs = new FakeDialogs();

        DocumentTabViewModel tab = DocumentTabViewModel.CreateRestored(buffer, null, dialogs, null, null, ViewMode.Raw);

        Assert.True(tab.IsBaselineUnknown);
        Assert.True(tab.IsDirty); // same text, but nothing proved it when it was restored

        Assert.True(await tab.SaveAsync(Ct));

        Assert.False(tab.IsBaselineUnknown);
        Assert.False(tab.IsDirty);
        Assert.Equal("changed by an agent\n", File.ReadAllText(path));
    }
}
