using System.Text;
using Folio.Core.Documents;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// The monitor against the real file system and real <see cref="FileSystemWatcher"/>s in a temp folder, with the
/// atomic save patterns agents use (tools/agent-sim). Fixtures are copied first and never written.
/// </summary>
/// <remarks>
/// These use real time. Each waits for an expected event (up to <see cref="Timeout"/>) and then for a quiet window to prove
/// nothing else arrives. The fake-clock tests cover the exact orderings; these prove the wiring to Windows works.
/// </remarks>
public sealed class FileChangeMonitorIntegrationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(1200);

    /// <summary>
    /// For tests that write a file in place. Such a write first makes the file empty and then fills it; when the machine stalls in
    /// between for longer than the default 75 ms, the monitor rightly reports the empty file first. These tests are about a write
    /// inside one quiet period, so they use a quiet period no usual stall reaches, still shorter than <see cref="Quiet"/>.
    /// </summary>
    private static readonly FileChangeMonitorOptions InPlaceWrite = new()
    {
        QuietPeriod = TimeSpan.FromMilliseconds(600),
        MaxDelay = TimeSpan.FromSeconds(5),
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Hash(byte[] bytes) => ContentHash.Compute(bytes);

    private static async Task<(TempDirectory Temp, string Path, FileChangeMonitor Monitor, IDisposable Watch)> StartAsync(FileChangeMonitorOptions? options = null)
    {
        var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
        var monitor = new FileChangeMonitor(options);
        IDisposable watch = monitor.WatchFile(path, Hash(await File.ReadAllBytesAsync(path, Ct)));
        await monitor.FlushAsync().WaitAsync(Timeout, Ct);
        return (temp, path, monitor, watch);
    }

    private static async Task<FileChange> NextFileChangeAsync(FileChangeMonitor monitor)
    {
        while (true)
        {
            ChangeEvent e = await monitor.Events.ReadAsync(Ct).AsTask().WaitAsync(Timeout, Ct);
            if (e is FileChange change)
            {
                return change;
            }
        }
    }

    /// <summary>Waits for the quiet window and returns whatever arrived in it.</summary>
    private static async Task<List<FileChange>> RestAsync(FileChangeMonitor monitor)
    {
        await Task.Delay(Quiet, Ct);
        await monitor.FlushAsync().WaitAsync(Timeout, Ct);
        var list = new List<FileChange>();
        while (monitor.Events.TryRead(out ChangeEvent? e))
        {
            if (e is FileChange change)
            {
                list.Add(change);
            }
        }

        return list;
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task TempThenRename_IsOneChangedWithTheFinalContent()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync();
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        byte[] next = Utf8("# rewritten by temp + rename\n");
        string tmp = path + ".agent.tmp";
        await File.WriteAllBytesAsync(tmp, next, Ct);
        AgentWrites.ReplaceByRename(tmp, path);

        FileChange change = await NextFileChangeAsync(monitor);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(Hash(next), change.Content!.Sha256);
        Assert.Equal(next, change.Content.Bytes!.Value.ToArray());
        Assert.Empty(await RestAsync(monitor));
    }

    [Fact]
    public async Task FileReplace_IsOneChanged()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync();
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        byte[] next = Utf8("# rewritten by File.Replace\n");
        string tmp = path + ".new";
        await File.WriteAllBytesAsync(tmp, next, Ct);
        File.Replace(tmp, path, path + ".bak");
        File.Delete(path + ".bak");

        FileChange change = await NextFileChangeAsync(monitor);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(Hash(next), change.Content!.Sha256);
        Assert.Empty(await RestAsync(monitor));
    }

    [Fact]
    public async Task DeleteThenCreate_IsOneChanged()
    {
        // The premise is a recreate inside the delete grace. With the default 300 ms a stalled CI runner sometimes took longer
        // between the delete and the write, and the monitor then rightly reported Deleted (main CI 49840749294). A grace no stall
        // reaches keeps the premise; what is checked (one Changed with the new bytes, nothing after) is unchanged.
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) =
            await StartAsync(InPlaceWrite with { DeleteConfirmDelay = TimeSpan.FromSeconds(5) });
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        byte[] next = Utf8("# recreated (git checkout style)\n");
        File.Delete(path);
        await Task.Delay(30, Ct);
        await File.WriteAllBytesAsync(path, next, Ct);

        FileChange change = await NextFileChangeAsync(monitor);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(Hash(next), change.Content!.Sha256);
        Assert.Empty(await RestAsync(monitor));
    }

    [Fact]
    public async Task RapidBurst_LandsOnTheFinalContent_WithFewEvents()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync();
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        byte[] last = [];
        for (int i = 0; i < 40; i++)
        {
            last = Utf8($"# burst {i}\n" + new string('x', i));
            string tmp = path + $".{i}.tmp";
            await File.WriteAllBytesAsync(tmp, last, Ct);
            AgentWrites.ReplaceByRename(tmp, path);
            await Task.Delay(5, Ct);
        }

        var events = new List<FileChange> { await NextFileChangeAsync(monitor) };
        events.AddRange(await RestAsync(monitor));
        Assert.All(events, e => Assert.Equal(FileChangeKind.Changed, e.Kind));
        Assert.Equal(Hash(last), events[^1].Content!.Sha256);

        // 40 writes in roughly 0.5 s: the debounce cap allows a probe every 400 ms, never one per write.
        Assert.InRange(events.Count, 1, 8);
    }

    [Fact]
    public async Task SelfSave_ThroughDocumentFile_IsNotReported_ButAnExternalWriteRightAfterIs()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync(InPlaceWrite);
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(1, 1, "Saved by Folio. ")]);
        SaveResult saved = await DocumentFile.SaveAsync(edited, monitor, Ct);
        Assert.Equal(SaveMethod.Replaced, saved.Method);
        Assert.Empty(await RestAsync(monitor));

        byte[] agent = Utf8("# the agent wrote this right after\n");
        await File.WriteAllBytesAsync(path, agent, Ct);
        FileChange change = await NextFileChangeAsync(monitor);
        Assert.Equal(saved.Disk.Sha256, change.PreviousSha256);
        Assert.Equal(Hash(agent), change.Content!.Sha256);
        Assert.Empty(await RestAsync(monitor));
    }

    [Fact]
    public async Task RenameAway_ThenBack_IsDeletedThenReappeared()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync();
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        string moved = temp.File("moved.md");
        File.Move(path, moved);
        FileChange deleted = await NextFileChangeAsync(monitor);
        Assert.Equal(FileChangeKind.Deleted, deleted.Kind);
        Assert.Equal(moved, deleted.RenamedTo, ignoreCase: true);

        File.Move(moved, path);
        FileChange back = await NextFileChangeAsync(monitor);
        Assert.Equal(FileChangeKind.Reappeared, back.Kind);
        Assert.False(back.ContentDiffers);
    }

    [Fact]
    public async Task FolderWatch_ReportsCreateRenameDelete()
    {
        using var temp = new TempDirectory();
        await using var monitor = new FileChangeMonitor();
        using IDisposable watch = monitor.WatchFolder(temp.Path);
        await monitor.FlushAsync().WaitAsync(Timeout, Ct);

        string a = temp.File("a.md");
        await File.WriteAllTextAsync(a, "a", Ct);
        Assert.Equal((a, FolderEntryChangeKind.Created), await NextFolderAsync(monitor));
        await Task.Delay(Quiet, Ct);

        string b = temp.File("b.md");
        File.Move(a, b);
        Assert.Equal((b, FolderEntryChangeKind.Renamed), await NextFolderAsync(monitor));
        await Task.Delay(Quiet, Ct);

        File.Delete(b);
        Assert.Equal((b, FolderEntryChangeKind.Deleted), await NextFolderAsync(monitor));
    }

    [Fact]
    public async Task NoHandleIsHeld_AgentsCanRenameAndDeleteWhileWatched()
    {
        (TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch) = await StartAsync();
        using TempDirectory _ = temp;
        await using FileChangeMonitor __ = monitor;
        using IDisposable ___ = watch;

        for (int i = 0; i < 20; i++)
        {
            await File.WriteAllTextAsync(path, $"v{i}", Ct);
            await Task.Delay(20, Ct);
            File.Move(path, path + ".x");
            File.Move(path + ".x", path);
        }

        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    private static async Task<(string Path, FolderEntryChangeKind Kind)> NextFolderAsync(FileChangeMonitor monitor)
    {
        while (true)
        {
            ChangeEvent e = await monitor.Events.ReadAsync(Ct).AsTask().WaitAsync(Timeout, Ct);
            if (e is FolderEntryChange change)
            {
                return (change.Path, change.Kind);
            }
        }
    }
}
