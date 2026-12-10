using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Watching;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Changes;

/// <summary>
/// A real <see cref="FileChangeMonitor"/> on a temp folder feeding a document's state machine on the system clock, with
/// the write patterns of tools/agent-sim (temp + rename bursts, in-place writes, delete + recreate). Fixtures are copied
/// first and never written. Real time, generous bounds: the fake-clock tests pin down the exact orderings.
/// </summary>
public sealed class ChangePipelineIntegrationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Live : IAsyncDisposable
    {
        private readonly IDisposable _watch;

        private Live(TempDirectory temp, string path, FileChangeMonitor monitor, IDisposable watch, TextDocument buffer, DocumentChangeStateMachine machine)
        {
            Temp = temp;
            Path = path;
            Monitor = monitor;
            _watch = watch;
            Buffer = buffer;
            Machine = machine;
        }

        public TempDirectory Temp { get; }

        public string Path { get; }

        public FileChangeMonitor Monitor { get; }

        public TextDocument Buffer { get; set; }

        public bool Dirty { get; set; }

        public DocumentChangeStateMachine Machine { get; }

        public int Reloads { get; private set; }

        public BufferState State => new(Buffer, Dirty);

        public static async Task<Live> StartAsync()
        {
            var temp = new TempDirectory();
            string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
            DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
            TextDocument buffer = load.Document!;
            var monitor = new FileChangeMonitor();
            IDisposable watch = monitor.WatchFile(path, buffer.Disk!.Sha256);
            await monitor.FlushAsync().WaitAsync(Timeout, Ct);
            return new Live(temp, path, monitor, watch, buffer, new DocumentChangeStateMachine(path, buffer.Disk.Sha256, autoReload: true));
        }

        /// <summary>Feeds monitor events and due work to the machine until <paramref name="done"/> holds, then for a quiet second.</summary>
        public async Task RunUntilAsync(Func<Live, bool> done)
        {
            DateTime deadline = DateTime.UtcNow + Timeout;
            DateTime? settledAt = null;
            while (true)
            {
                while (Monitor.Events.TryRead(out ChangeEvent? e))
                {
                    if (e is FileChange change)
                    {
                        DiskContent? content = change.Content is { } snapshot ? DiskContent.Decode(change.Path, snapshot) : null;
                        Run(Machine.OnFileChange(change, content, State));
                    }
                }

                Run(Machine.ProcessDue(State));
                if (done(this))
                {
                    settledAt ??= DateTime.UtcNow;
                    if (DateTime.UtcNow - settledAt > TimeSpan.FromSeconds(1))
                    {
                        Assert.True(done(this), "The condition stopped holding during the quiet second.");
                        return;
                    }
                }
                else
                {
                    settledAt = null;
                }

                Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the document to settle.");
                await Task.Delay(20, Ct);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _watch.Dispose();
            await Monitor.DisposeAsync();
            Temp.Dispose();
        }

        private void Run(IReadOnlyList<DocumentChangeEffect> effects)
        {
            foreach (DocumentChangeEffect effect in effects)
            {
                switch (effect)
                {
                    case ReloadRequested reload when !Dirty || reload.IsExplicit:
                        Buffer = reload.Content.Document!;
                        Dirty = false;
                        Reloads++;
                        Run(Machine.OnReloadCompleted(ReloadOutcome.Applied, State));
                        break;
                    case ReloadRequested:
                        Run(Machine.OnReloadCompleted(ReloadOutcome.BufferDirty, State));
                        break;
                    case DiskAdopted adopted:
                        Buffer = Buffer.WithDisk(adopted.Content.Disk);
                        Dirty = false;
                        break;
                }
            }
        }
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task AgentBurst_OfTempRenameWrites_LandsOnTheFinalContent()
    {
        await using Live live = await Live.StartAsync();
        string final = string.Empty;
        for (int i = 1; i <= 50; i++)
        {
            final = $"# revision {i}\n\nwritten by temp + rename\n";
            string temp = live.Path + $".{i}.tmp";
            await File.WriteAllBytesAsync(temp, Utf8(final), Ct);
            AgentWrites.ReplaceByRename(temp, live.Path);
            await Task.Delay(10, Ct);
        }

        await live.RunUntilAsync(l => l.Buffer.Text == final);
        Assert.Null(live.Machine.Notice);
        Assert.InRange(live.Reloads, 1, 50);
    }

    [Fact]
    public async Task InPlaceWrites_ToACleanDocument_AreReloaded()
    {
        await using Live live = await Live.StartAsync();
        await File.WriteAllBytesAsync(live.Path, Utf8("# in place\n"), Ct);
        await live.RunUntilAsync(l => l.Buffer.Text == "# in place\n");
    }

    [Fact]
    public async Task DirtyDocument_IsNeverReloaded_AndGetsTheDivergedNotice()
    {
        await using Live live = await Live.StartAsync();
        live.Buffer = DiskContent.FromBytes(live.Path, Utf8("# mine\n")).Document!;
        live.Dirty = true;
        await File.WriteAllBytesAsync(live.Path, Utf8("# theirs\n"), Ct);

        await live.RunUntilAsync(l => l.Machine.Notice?.Kind == ExternalChangeKind.Diverged);
        Assert.Equal("# mine\n", live.Buffer.Text);
        Assert.Equal(0, live.Reloads);
    }

    [Fact]
    public async Task DeleteAndRecreate_WithinTheGracePeriod_IsAModification()
    {
        await using Live live = await Live.StartAsync();
        File.Delete(live.Path);
        await Task.Delay(800, Ct); // Past the monitor's 300 ms confirm delay, inside the 3 s grace period.
        await File.WriteAllBytesAsync(live.Path, Utf8("# recreated\n"), Ct);

        await live.RunUntilAsync(l => l.Buffer.Text == "# recreated\n");
        Assert.Null(live.Machine.Notice);
    }

    [Fact]
    public async Task Deleted_ShowsTheDeletedNotice_AfterTheGracePeriod()
    {
        await using Live live = await Live.StartAsync();
        File.Delete(live.Path);
        await live.RunUntilAsync(l => l.Machine.Notice?.Kind == ExternalChangeKind.Deleted);
    }

    [Fact]
    public async Task OwnSave_ThroughTheMonitor_RaisesNoNotice()
    {
        await using Live live = await Live.StartAsync();
        TextDocument edited = live.Buffer.ApplyEdits([new TextEdit(1, 1, 1, 1, "saved by Folio ")]);
        SaveResult result = await DocumentFile.SaveAsync(edited, live.Monitor, Ct);
        live.Buffer = result.Document;
        live.Machine.OnSynced(result.Document.Disk!);

        await Task.Delay(1500, Ct);
        await live.RunUntilAsync(l => l.Machine.Notice is null);
        Assert.Equal(0, live.Reloads);
        Assert.Null(live.Machine.Notice);
    }
}
