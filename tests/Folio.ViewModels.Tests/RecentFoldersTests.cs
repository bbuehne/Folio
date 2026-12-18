using Folio.Core.Recent;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>File > Open Recent's folder section and the command behind it (folio-y2u.9, ADR 0525 addendum).</summary>
public sealed class RecentFoldersTests
{
    private static string Folder(TestApp t, string name)
    {
        string path = t.Temp.File(name);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public async Task Opening_folders_lists_them_newest_first_and_the_recent_files_stay_empty()
    {
        using var t = new TestApp();
        string a = Folder(t, "a");
        string b = Folder(t, "b");

        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, a, Ct);
        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, b, Ct);

        Assert.Equal([b, a], t.App.RecentFolders.Select(e => e.Path), StringComparer.OrdinalIgnoreCase);
        Assert.Empty(t.App.RecentFiles);
    }

    [Fact]
    public void The_list_holds_at_most_the_stores_folder_limit()
    {
        using var t = new TestApp();
        for (int i = 0; i < RecentStoreOptions.DefaultMaxFolders + 3; i++)
        {
            t.Recent.AddFolder(Folder(t, $"f{i}"));
        }

        Assert.Equal(RecentStoreOptions.DefaultMaxFolders, t.App.RecentFolders.Count);
        Assert.EndsWith("f12", t.App.RecentFolders[0].Path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_property_follows_the_store_through_the_dispatcher()
    {
        using var t = new TestApp();
        t.Dispatcher.Deferred = true;
        var changed = new List<string?>();
        t.App.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        t.Recent.AddFolder(Folder(t, "late"));
        Assert.Empty(t.App.RecentFolders); // posted, not run
        t.Dispatcher.Pump();

        Assert.Single(t.App.RecentFolders);
        Assert.Contains(nameof(AppViewModel.RecentFolders), changed);
    }

    [Fact]
    public async Task The_command_needs_a_path_argument()
    {
        using var t = new TestApp();

        await Assert.ThrowsAsync<ArgumentException>(() => t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, null, Ct));
    }

    [Fact]
    public async Task A_recent_folder_opens_as_the_workspace_of_the_most_recent_window_without_a_new_window()
    {
        using var t = new TestApp();
        string folder = Folder(t, "proj");
        WindowViewModel window = t.App.NewWindow();

        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, folder, Ct);

        Assert.Same(window, Assert.Single(t.App.Windows));
        Assert.Equal(folder, window.WorkspaceRoot, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_recent_folder_opens_in_a_new_window_when_the_window_already_shows_another_folder()
    {
        using var t = new TestApp();
        string first = Folder(t, "first");
        string second = Folder(t, "second");
        WindowViewModel window = t.App.NewWindow();
        await window.OpenFolderAsync(first);

        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, second, Ct);

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Equal(first, window.WorkspaceRoot, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(t.App.Windows, w => string.Equals(w.WorkspaceRoot, second, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_missing_folder_is_reported_and_removed_when_the_user_agrees()
    {
        using var t = new TestApp();
        string gone = Folder(t, "gone");
        t.Recent.AddFolder(gone);
        Directory.Delete(gone);
        t.Dialogs.ConfirmAnswers.Enqueue(true);

        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, gone, Ct);

        ConfirmRequest asked = Assert.Single(t.Dialogs.Confirms);
        Assert.Contains(gone, asked.Message, StringComparison.Ordinal);
        Assert.Empty(t.App.RecentFolders);
        Assert.Empty(t.App.Windows); // nothing opened
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_missing_folder_stays_in_the_list_when_the_user_declines()
    {
        using var t = new TestApp();
        string gone = Folder(t, "gone");
        t.Recent.AddFolder(gone);
        Directory.Delete(gone);
        t.Dialogs.ConfirmAnswers.Enqueue(false);

        await t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenRecentFolder, gone, Ct);

        Assert.Single(t.App.RecentFolders);
        Assert.Empty(t.App.Windows);
    }

    [Fact]
    public async Task Clearing_the_store_empties_the_folder_list_and_leaves_the_files()
    {
        using var t = new TestApp();
        string file = t.Temp.Write("a.md", "a\n");
        await t.App.OpenPathsAsync([file, Folder(t, "p")], newWindow: false, Ct);
        Assert.Single(t.App.RecentFolders);

        t.Recent.Clear(RecentKind.Folder);

        Assert.Empty(t.App.RecentFolders);
        Assert.Single(t.App.RecentFiles);
    }
}
