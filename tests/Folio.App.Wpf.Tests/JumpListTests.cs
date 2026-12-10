using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Shell;
using Folio.App.Wpf.Services;
using Folio.Core.CommandLine;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The jump list up to the shell seam (folio-72m.11, ADR 0184): MRU to entries, quoting, the cap, the service that keeps
/// the list current, and the WPF tasks built from entries. Nothing here applies a jump list to the real taskbar: that
/// would write the user's Folio taskbar state, and the one place that does is not run with an overridden data directory.
/// </summary>
public sealed class JumpListTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort: a leftover temp folder must not fail a test.
        }
    }

    private static RecentEntry Entry(string path) => new(path, DateTimeOffset.UnixEpoch, false);

    private static IReadOnlyList<RecentEntry> Entries(params string[] paths) => [.. paths.Select(Entry)];

    private RecentStore CreateStore() =>
        new(AppPaths.Resolve(_dir, _ => null, _ => _dir), new RecentStoreOptions { ExistenceCheck = (_, _, _) => Task.FromResult(true) });

    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int argc);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);

    /// <summary>Splits like Windows does when a launched program starts, so the test checks what Folio would receive.</summary>
    private static string[] SplitLikeWindows(string arguments)
    {
        IntPtr argv = CommandLineToArgvW("folio.exe " + arguments, out int count);
        try
        {
            return [.. Enumerable.Range(1, count - 1).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!)];
        }
        finally
        {
            LocalFree(argv);
        }
    }

    // ---- mapping ----

    [Fact]
    public void Entries_have_the_file_name_as_title_the_path_as_description_and_a_category_each()
    {
        IReadOnlyList<JumpListEntry> map = JumpListMapper.Map(Entries(@"C:\Docs\notes.md"), Entries(@"C:\Work\project"));

        Assert.Collection(
            map,
            file =>
            {
                Assert.Equal(RecentKind.File, file.Kind);
                Assert.Equal("notes.md", file.Title);
                Assert.Equal(@"C:\Docs\notes.md", file.Description);
                Assert.Equal("Recent files", file.Category);
            },
            folder =>
            {
                Assert.Equal(RecentKind.Folder, folder.Kind);
                Assert.Equal("project", folder.Title);
                Assert.Equal("Recent folders", folder.Category);
            });
    }

    [Fact]
    public void Entries_keep_the_order_of_the_store()
    {
        IReadOnlyList<JumpListEntry> map = JumpListMapper.Map(Entries(@"C:\a\one.md", @"C:\a\two.md", @"C:\a\three.md"), []);

        Assert.Equal(["one.md", "two.md", "three.md"], map.Select(e => e.Title));
    }

    [Fact]
    public void Two_files_with_one_name_get_their_folder_added_to_tell_them_apart()
    {
        IReadOnlyList<JumpListEntry> map = JumpListMapper.Map(Entries(@"C:\alpha\README.md", @"C:\beta\readme.md", @"C:\beta\other.md"), []);

        Assert.Equal(["README.md (alpha)", "readme.md (beta)", "other.md"], map.Select(e => e.Title));
    }

    [Fact]
    public void A_drive_root_folder_uses_its_path_as_the_title()
    {
        JumpListEntry entry = Assert.Single(JumpListMapper.Map([], Entries(@"D:\")));

        Assert.Equal(@"D:\", entry.Title);
    }

    // ---- arguments ----

    [Theory]
    [InlineData(@"C:\Docs\plain.md")]
    [InlineData(@"C:\My Docs\with space.md")]
    [InlineData(@"C:\Dir With Space\")]
    [InlineData(@"C:\trailing backslash\folder\")]
    [InlineData(@"\\server\share\team notes\a.md")]
    [InlineData(@"C:\-dash-first\--new-window.md")]
    [InlineData(@"C:\odd (1) & [2] 'quote' ^caret %PATH%\x.md")]
    public void Arguments_start_Folio_with_exactly_that_path_as_its_one_target(string path)
    {
        JumpListEntry entry = Assert.Single(JumpListMapper.Map(Entries(path), []));

        string[] args = SplitLikeWindows(entry.Arguments);
        Assert.Equal(["--", path], args);

        // And Folio's own parser reads them as one path to open, not as options.
        CommandLineParseResult parsed = CommandLineParser.Parse(args, @"C:\somewhere");
        Assert.Equal(CommandLineAction.Run, parsed.Action);
        OpenTarget target = Assert.Single(parsed.Options!.Targets);
        Assert.Equal(path, target.Path);
        Assert.False(parsed.Options.NewWindow);
        Assert.False(parsed.Options.Wait);
    }

    // ---- cap ----

    [Fact]
    public void Files_are_capped_at_ten()
    {
        IReadOnlyList<JumpListEntry> map = JumpListMapper.Map(Entries([.. Enumerable.Range(1, 25).Select(i => $@"C:\d\f{i}.md")]), []);

        Assert.Equal(JumpListMapper.MaxItems, map.Count);
        Assert.Equal("f1.md", map[0].Title);
        Assert.Equal("f10.md", map[^1].Title);
    }

    [Fact]
    public void Some_slots_stay_for_folders_when_there_are_many_files_and_unused_ones_go_to_files()
    {
        string[] manyFiles = [.. Enumerable.Range(1, 25).Select(i => $@"C:\d\f{i}.md")];
        string[] manyFolders = [.. Enumerable.Range(1, 8).Select(i => $@"C:\w\p{i}")];

        IReadOnlyList<JumpListEntry> both = JumpListMapper.Map(Entries(manyFiles), Entries(manyFolders));
        Assert.Equal(JumpListMapper.MaxItems, both.Count);
        Assert.Equal(7, both.Count(e => e.Kind == RecentKind.File));
        Assert.Equal(3, both.Count(e => e.Kind == RecentKind.Folder));

        IReadOnlyList<JumpListEntry> fewFiles = JumpListMapper.Map(Entries(manyFiles[..2]), Entries(manyFolders));
        Assert.Equal(2, fewFiles.Count(e => e.Kind == RecentKind.File));
        Assert.Equal(8, fewFiles.Count(e => e.Kind == RecentKind.Folder));

        Assert.Empty(JumpListMapper.Map([], []));
    }

    // ---- service ----

    private sealed class FakeSink : IJumpListSink
    {
        public List<IReadOnlyList<JumpListEntry>> Applied { get; } = [];

        public Exception? Failure { get; set; }

        public event EventHandler<IReadOnlyList<JumpListEntry>>? EntriesRemovedByUser;

        public void Apply(IReadOnlyList<JumpListEntry> entries)
        {
            Applied.Add(entries);
            if (Failure is not null)
            {
                throw Failure;
            }
        }

        public void RemoveByUser(params JumpListEntry[] entries) => EntriesRemovedByUser?.Invoke(this, entries);
    }

    /// <summary>A UI thread the test drives by hand: posted work waits until <see cref="Pump"/>.</summary>
    private sealed class ManualUi
    {
        private readonly Queue<Action> _queue = new();

        public int Pending => _queue.Count;

        public void Post(Action action) => _queue.Enqueue(action);

        public void Pump()
        {
            while (_queue.Count > 0)
            {
                _queue.Dequeue()();
            }
        }
    }

    [Fact]
    public void The_service_applies_the_current_list_once_started_and_again_after_every_change_without_applying_inline()
    {
        using RecentStore store = CreateStore();
        store.AddFile(@"C:\Docs\first.md");
        var sink = new FakeSink();
        var ui = new ManualUi();
        using var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);

        service.Start();
        Assert.Empty(sink.Applied); // posted, not run on the caller
        ui.Pump();
        Assert.Equal(["first.md"], sink.Applied[^1].Select(e => e.Title));

        store.AddFile(@"C:\Docs\second.md");
        Assert.Single(sink.Applied);
        ui.Pump();
        Assert.Equal(["second.md", "first.md"], sink.Applied[^1].Select(e => e.Title));

        store.AddFolder(@"C:\Work\proj");
        ui.Pump();
        Assert.Equal(["second.md", "first.md", "proj"], sink.Applied[^1].Select(e => e.Title));

        store.Remove(RecentKind.File, @"C:\Docs\first.md");
        ui.Pump();
        Assert.Equal(["second.md", "proj"], sink.Applied[^1].Select(e => e.Title));
    }

    [Fact]
    public void A_burst_of_changes_is_one_apply_that_shows_the_final_list()
    {
        using RecentStore store = CreateStore();
        var sink = new FakeSink();
        var ui = new ManualUi();
        using var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);
        service.Start();
        ui.Pump();
        sink.Applied.Clear();

        for (int i = 1; i <= 15; i++)
        {
            store.AddFile($@"C:\d\f{i}.md");
        }

        Assert.Equal(1, ui.Pending);
        ui.Pump();
        IReadOnlyList<JumpListEntry> only = Assert.Single(sink.Applied);
        Assert.Equal("f15.md", only[0].Title);
        Assert.Equal(JumpListMapper.MaxItems, only.Count);
    }

    [Fact]
    public void Clearing_the_recent_list_clears_the_jump_list()
    {
        using RecentStore store = CreateStore();
        store.AddFile(@"C:\Docs\a.md");
        var sink = new FakeSink();
        var ui = new ManualUi();
        using var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);
        service.Start();
        ui.Pump();

        store.Clear(RecentKind.File);
        ui.Pump();

        Assert.Empty(sink.Applied[^1]);
    }

    [Fact]
    public void An_item_the_user_removes_from_the_jump_list_leaves_the_recent_list_too()
    {
        using RecentStore store = CreateStore();
        store.AddFile(@"C:\Docs\keep.md");
        store.AddFile(@"C:\Docs\drop.md");
        var sink = new FakeSink();
        var ui = new ManualUi();
        using var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);
        service.Start();
        ui.Pump();
        JumpListEntry drop = sink.Applied[^1].Single(e => e.Title == "drop.md");

        sink.RemoveByUser(drop);

        Assert.Equal([@"C:\Docs\keep.md"], store.Files.Select(f => f.Path));
        ui.Pump();
        Assert.Equal(["keep.md"], sink.Applied[^1].Select(e => e.Title));
    }

    [Fact]
    public void A_failing_shell_call_is_swallowed_and_the_next_change_tries_again()
    {
        using RecentStore store = CreateStore();
        var sink = new FakeSink { Failure = new COMException("the shell said no") };
        var ui = new ManualUi();
        using var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);
        service.Start();

        ui.Pump(); // must not throw
        sink.Failure = null;
        store.AddFile(@"C:\Docs\a.md");
        ui.Pump();

        Assert.Equal(2, sink.Applied.Count);
        Assert.Equal(["a.md"], sink.Applied[^1].Select(e => e.Title));
    }

    [Fact]
    public void After_dispose_the_service_no_longer_applies()
    {
        using RecentStore store = CreateStore();
        var sink = new FakeSink();
        var ui = new ManualUi();
        var service = new JumpListService(store, sink, ui.Post, NullLogger.Instance);
        service.Start();
        service.Dispose();

        store.AddFile(@"C:\Docs\late.md");
        ui.Pump();

        Assert.Empty(sink.Applied);
    }

    // ---- WPF tasks ----

    [Fact]
    public void The_wpf_tasks_start_folio_with_the_entry_arguments_in_a_custom_category()
    {
        IReadOnlyList<JumpListEntry> map = JumpListMapper.Map(Entries(@"C:\My Docs\a b.md"), Entries(@"C:\Work\proj"));

        IReadOnlyList<JumpTask> tasks = WpfJumpListSink.CreateTasks(map, @"C:\Apps\Folio\Folio.exe");

        Assert.Equal(2, tasks.Count);
        JumpTask file = tasks[0];
        Assert.Equal("a b.md", file.Title);
        Assert.Equal(@"C:\My Docs\a b.md", file.Description);
        Assert.Equal(@"C:\Apps\Folio\Folio.exe", file.ApplicationPath);
        Assert.Equal(@"C:\Apps\Folio\Folio.exe", file.IconResourcePath);
        Assert.Equal("-- \"C:\\My Docs\\a b.md\"", file.Arguments);
        Assert.Equal("Recent files", file.CustomCategory);
        Assert.Equal("Recent folders", tasks[1].CustomCategory);
    }
}
