using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;

namespace Folio.ViewModels.Tests;

/// <summary>Read-only files in Save All, close-with-Save and exit (ADR 0809, folio-6ef). Temp files only.</summary>
public sealed class ReadOnlySaveTests
{
    private static async Task<DocumentTabViewModel> OpenDirtyReadOnlyAsync(WindowViewModel window, string path)
    {
        DocumentTabViewModel tab = await OpenDirtyAsync(window, path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        await tab.RefreshFileAttributesAsync(); // the newest refresh wins over the one the open started
        Assert.True(tab.IsReadOnly);
        return tab;
    }

    private static void Release(params string[] paths)
    {
        foreach (string p in paths)
        {
            File.SetAttributes(p, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task Save_all_skip_saves_the_rest_names_the_file_and_leaves_it_dirty()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        string c = t.Temp.Write("c.md", "c\n");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyAsync(window, a);
        DocumentTabViewModel tb = await OpenDirtyReadOnlyAsync(window, b);
        await OpenDirtyAsync(window, c);
        t.Dialogs.ChoiceAnswers.Enqueue(SaveBatch.SkipChoice);

        try
        {
            Assert.False(await window.SaveAllAsync(Ct));

            ChoiceRequest ask = Assert.Single(t.Dialogs.Choices);
            Assert.Contains(b, ask.Message);
            Assert.DoesNotContain(a, ask.Message);
            Assert.Equal([SaveBatch.SaveAsChoice, SaveBatch.SkipChoice], ask.Options.Select(o => o.Id));
            Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct));
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
            Assert.Equal("edit c\n", await File.ReadAllTextAsync(c, Ct)); // the later tab was not held up
            Assert.True(tb.IsDirty);
            Assert.Empty(t.Dialogs.Errors);
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Save_all_save_as_writes_a_copy_and_the_original_is_untouched()
    {
        using var t = new TestApp();
        string b = t.Temp.Write("b.md", "b\n");
        string copy = t.Temp.File("b-copy.md");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tb = await OpenDirtyReadOnlyAsync(window, b);
        t.Dialogs.ChoiceAnswers.Enqueue(SaveBatch.SaveAsChoice);
        t.Dialogs.SaveAsAnswers.Enqueue(copy);

        try
        {
            Assert.True(await window.SaveAllAsync(Ct));

            Assert.Equal("edit b\n", await File.ReadAllTextAsync(copy, Ct));
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
            Assert.False(tb.IsDirty);
            Assert.Equal(copy, tb.FilePath);
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Save_all_cancel_or_a_cancelled_save_as_keeps_the_tab_dirty()
    {
        using var t = new TestApp();
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tb = await OpenDirtyReadOnlyAsync(window, b);
        t.Dialogs.ChoiceAnswers.Enqueue(null); // Cancel
        t.Dialogs.ChoiceAnswers.Enqueue(SaveBatch.SaveAsChoice);
        t.Dialogs.SaveAsAnswers.Enqueue(null); // the Save As dialog is cancelled

        try
        {
            Assert.False(await window.SaveAllAsync(Ct));
            Assert.False(await window.SaveAllAsync(Ct));

            Assert.True(tb.IsDirty);
            Assert.Equal(b, tb.FilePath);
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Close_tab_with_save_offers_save_as_or_cancel_only_and_never_closes_on_skip_or_cancel()
    {
        using var t = new TestApp();
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tb = await OpenDirtyReadOnlyAsync(window, b);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        t.Dialogs.ChoiceAnswers.Enqueue(null);

        try
        {
            Assert.False(await window.CloseTabAsync(tb, Ct));

            Assert.Contains(tb, window.Tabs);
            Assert.True(tb.IsDirty);
            ChoiceRequest ask = Assert.Single(t.Dialogs.Choices);
            Assert.Equal([SaveBatch.SaveAsChoice], ask.Options.Select(o => o.Id));
            Assert.Contains(b, ask.Message);

            // Save As to a free name lets the close go on.
            string copy = t.Temp.File("copy.md");
            t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
            t.Dialogs.ChoiceAnswers.Enqueue(SaveBatch.SaveAsChoice);
            t.Dialogs.SaveAsAnswers.Enqueue(copy);
            Assert.True(await window.CloseTabAsync(tb, Ct));
            Assert.Equal("edit b\n", await File.ReadAllTextAsync(copy, Ct));
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Close_window_with_save_stops_and_keeps_the_window_when_the_read_only_choice_is_cancelled()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel keep = t.App.NewWindow();
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyAsync(window, a);
        DocumentTabViewModel tb = await OpenDirtyReadOnlyAsync(window, b);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        t.Dialogs.ChoiceAnswers.Enqueue(null);

        try
        {
            Assert.False(await window.CloseAsync(Ct));

            Assert.False(window.IsClosed);
            Assert.Contains(window, t.App.Windows);
            Assert.True(tb.IsDirty);
            Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct)); // saved before the stop
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
            Assert.Single(t.Dialogs.Choices);
            GC.KeepAlive(keep);
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Exit_with_save_does_not_exit_while_a_read_only_tab_is_unsaved_and_exits_after_save_as()
    {
        using var t = new TestApp();
        string b = t.Temp.Write("b.md", "b\n");
        string copy = t.Temp.File("copy.md");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyReadOnlyAsync(window, b);
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;

        try
        {
            t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
            t.Dialogs.ChoiceAnswers.Enqueue(null);
            Assert.False(await t.App.ExitAsync(Ct));
            Assert.Equal(0, shutdowns);
            Assert.Single(t.App.Windows);

            t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
            t.Dialogs.ChoiceAnswers.Enqueue(SaveBatch.SaveAsChoice);
            t.Dialogs.SaveAsAnswers.Enqueue(copy);
            Assert.True(await t.App.ExitAsync(Ct));
            Assert.Equal(1, shutdowns);
            Assert.Equal("edit b\n", await File.ReadAllTextAsync(copy, Ct));
            Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        }
        finally
        {
            Release(b);
        }
    }

    [Fact]
    public async Task Dont_save_still_discards_a_read_only_tab_without_the_read_only_message()
    {
        using var t = new TestApp();
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyReadOnlyAsync(window, b);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);

        try
        {
            Assert.True(await t.App.ExitAsync(Ct));
            Assert.Empty(t.Dialogs.Choices);
        }
        finally
        {
            Release(b);
        }
    }
}
