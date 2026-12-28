using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.TabColors;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Settings;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.IO;

/// <summary>
/// The recent list and the tab colors when another program holds their file while Folio starts (folio-yzu.2, ADR 0060 addendum): what
/// is in the file is never replaced by less. A short hold is waited out; after a longer one the file is read and merged before the
/// first write.
/// </summary>
public sealed class UnreadableStoreFilesTests : IDisposable
{
    private const string Recent = """
        { "schemaVersion": 1,
          "files": [ { "path": "C:\\Docs\\pinned.md", "lastOpened": "2026-01-02T00:00:00+00:00", "pinned": true },
                     { "path": "C:\\Docs\\old.md", "lastOpened": "2026-01-01T00:00:00+00:00", "pinned": false } ],
          "folders": [ { "path": "C:\\Docs", "lastOpened": "2026-01-01T00:00:00+00:00", "pinned": false } ] }
        """;

    private const string Colors = """
        { "schemaVersion": 1, "rules": [ { "path": "C:\\repo", "color": "blue" }, { "path": "C:\\other", "color": "green" } ] }
        """;

    private readonly TempDirectory _temp = new();
    private readonly AppPaths _paths;

    public UnreadableStoreFilesTests()
    {
        _paths = AppPaths.Resolve(_temp.Path, _ => null, _ => throw new InvalidOperationException("No real known folders."));
        Write(_paths.RecentFile, HereInJson(Recent));
        Write(_paths.TabColorsFile, HereInJson(Colors));
    }

    public void Dispose() => _temp.Dispose();

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void A_short_hold_at_start_is_waited_out()
    {
        FileStream first = Hold(_paths.RecentFile);
        using var recent = new RecentStore(_paths, new RecentStoreOptions { TransientPause = _ => first.Dispose() });
        Assert.Empty(recent.Diagnostics);
        Assert.Equal(2, recent.Files.Count);

        FileStream second = Hold(_paths.TabColorsFile);
        using var colors = new TabColorStore(_paths, new TabColorStoreOptions { TransientPause = _ => second.Dispose() });
        Assert.Empty(colors.Diagnostics);
        Assert.Equal(2, colors.Rules.Count);
    }

    [Fact]
    public void The_recent_list_is_merged_with_a_file_that_could_not_be_read_at_start()
    {
        RecentStore store;
        using (Hold(_paths.RecentFile))
        {
            store = new RecentStore(_paths);
            Assert.Empty(store.Files);
            store.AddFile(Here(@"C:\Docs\new.md"));
            store.AddFile(Here(@"C:\docs\PINNED.md"));
            Assert.False(store.Flush());
            Assert.Contains(store.Diagnostics, d => d.Code == RecentDiagnosticCode.UnreadableFile);
            Assert.Contains(store.Diagnostics, d => d.Code == RecentDiagnosticCode.WriteFailed);
        }

        using (store)
        {
            // The queued background write may get there first; either way the lists end up merged.
            Assert.True(store.Flush());
            Assert.Empty(store.Diagnostics);
            Assert.Equal([Here(@"C:\docs\PINNED.md"), Here(@"C:\Docs\new.md"), Here(@"C:\Docs\old.md")], store.Files.Select(f => f.Path));
            Assert.True(store.Files[0].Pinned);
            Assert.Equal([Here(@"C:\Docs")], store.Folders.Select(f => f.Path));
        }

        using var again = new RecentStore(_paths);
        Assert.Equal(3, again.Files.Count);
        Assert.Single(again.Folders);
    }

    [Fact]
    public async Task Merging_the_recent_list_raises_Changed_once_and_keeps_the_limit()
    {
        RecentStore store;
        var events = new List<RecentChangedEventArgs>();
        using (Hold(_paths.RecentFile))
        {
            store = new RecentStore(_paths, new RecentStoreOptions { MaxFiles = 1 });
            store.AddFile(Here(@"C:\Docs\new.md"));
            Assert.False(store.Flush());
            store.Changed += (_, e) =>
            {
                lock (events)
                {
                    events.Add(e);
                }
            };
        }

        int EventCount()
        {
            lock (events)
            {
                return events.Count;
            }
        }

        using (store)
        {
            Assert.True(store.Flush());
            Assert.True(store.Flush());
            Assert.Equal([Here(@"C:\Docs\pinned.md"), Here(@"C:\Docs\new.md")], store.Files.Select(f => f.Path)); // pinned ones do not count
            await StoreRecorder.WaitUntil(() => EventCount() > 0); // the queued background write may be the one that merges
            lock (events)
            {
                RecentChangedEventArgs only = Assert.Single(events);
                Assert.True(only.FilesChanged && only.FoldersChanged);
            }
        }
    }

    [Fact]
    public async Task Tab_colors_are_merged_with_a_file_that_could_not_be_read_at_start()
    {
        TabColorStore store;
        int changes = 0;
        using (Hold(_paths.TabColorsFile))
        {
            store = new TabColorStore(_paths);
            Assert.Empty(store.Rules);
            store.SetRule(Here(@"C:\repo"), TabColor.Red);
            store.SetRule(Here(@"C:\new"), TabColor.Pink);
            Assert.False(store.Flush());
            store.Changed += (_, _) => Interlocked.Increment(ref changes);
        }

        using (store)
        {
            Assert.True(store.Flush());
            Assert.Empty(store.Diagnostics);
            await StoreRecorder.WaitUntil(() => Volatile.Read(ref changes) == 1);
            Assert.Equal(TabColor.Red, store.RuleAt(Here(@"C:\repo"))!.Color); // the newer choice
            Assert.Equal(TabColor.Green, store.RuleAt(Here(@"C:\other"))!.Color);
        }

        using var again = new TabColorStore(_paths);
        Assert.Equal(3, again.Rules.Count);
    }

    [Fact]
    public void A_file_that_stays_unreadable_until_the_end_is_left_as_it_was()
    {
        RecentStore recent;
        TabColorStore colors;
        using (Hold(_paths.RecentFile))
        using (Hold(_paths.TabColorsFile))
        {
            recent = new RecentStore(_paths);
            recent.AddFile(Here(@"C:\Docs\new.md"));
            recent.Dispose();
            colors = new TabColorStore(_paths);
            colors.SetRule(Here(@"C:\new"), TabColor.Pink);
            colors.Dispose();
        }

        // What a background write does that was queued before the end and only gets its turn now.
        Assert.False(recent.Flush());
        Assert.False(colors.Flush());
        Assert.Equal(HereInJson(Recent), File.ReadAllText(_paths.RecentFile));
        Assert.Equal(HereInJson(Colors), File.ReadAllText(_paths.TabColorsFile));
    }

    [Fact]
    public void A_file_deleted_before_it_could_be_read_does_not_stop_the_first_write()
    {
        RecentStore store;
        using (Hold(_paths.RecentFile))
        {
            store = new RecentStore(_paths);
        }

        File.Delete(_paths.RecentFile);
        using (store)
        {
            store.AddFile(Here(@"C:\Docs\new.md"));
            Assert.True(store.Flush());
        }

        Assert.Contains("new.md", File.ReadAllText(_paths.RecentFile), StringComparison.Ordinal);
    }
}
