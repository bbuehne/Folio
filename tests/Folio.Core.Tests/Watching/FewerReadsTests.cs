using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// The monitor reads watched files as rarely as it can, because on Windows every read can make another program's
/// replace-rename of the file fail (folio-53e, ADR 0375, ADR 0342 amendment). Fake clock, file system and watchers.
/// </summary>
public sealed class FewerReadsTests
{
    [Fact]
    public void ActivityOnASiblingName_PushesAPendingProbeBack_SoItDoesNotLandInTheNextSave()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "v0");
        string tmp = EngineHarness.P("a.md.agent.tmp");
        int before = h.Fs.ReadsOf(path);

        h.Fs.Write(path, "v1");
        h.Watchers.Changed(path); // Probe due in 75 ms.
        h.RunMs(60);
        h.Fs.Write(tmp, "v2"); // The agent starts its next save: a temp file next to the watched one.
        h.Watchers.Created(tmp);
        h.RunMs(60); // 120 ms after the change: without the deferral the probe would have run at 75 ms.
        Assert.Equal(before, h.Fs.ReadsOf(path));

        h.Fs.Rename(tmp, path);
        h.Watchers.Renamed(tmp, path);
        h.RunMs(200);

        // One read, after the save: it sees the final content.
        Assert.Equal(1, h.Fs.ReadsOf(path) - before);
        Assert.Equal(EngineHarness.Hash("v2"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void SiblingActivity_NeverDelaysAProbePastMaxDelay()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "v0");
        string other = EngineHarness.P("build.log");

        h.Fs.Write(path, "v1");
        h.Watchers.Changed(path);
        for (int elapsed = 0; elapsed < 1000; elapsed += 20)
        {
            h.Fs.Write(other, $"line {elapsed}"); // A busy neighbour that never goes quiet.
            h.Watchers.Changed(other);
            h.RunMs(20);
            if (h.FileChanges.Any())
            {
                Assert.InRange(elapsed, 0, (int)options.MaxDelay.TotalMilliseconds);
                return;
            }
        }

        Assert.Fail("The probe was delayed past MaxDelay by activity on another name.");
    }

    [Fact]
    public void AProbe_RestartsTheHashSweepInterval()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "aaaa");

        // Half an interval later the file changes and is probed (read) because of its notification.
        h.RunFor(options.HashSweepInterval / 2);
        h.Fs.Write(path, "bbbb");
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Single(h.FileChanges);
        int reads = h.Fs.ReadsOf(path);

        // When the original sweep time comes, the file was read recently: no sweep read.
        h.RunFor((options.HashSweepInterval / 2) + TimeSpan.FromSeconds(5));
        Assert.Equal(reads, h.Fs.ReadsOf(path));

        // A full interval after that probe the sweep reads it once.
        h.RunFor(options.HashSweepInterval / 2);
        Assert.Equal(reads + 1, h.Fs.ReadsOf(path));
    }

    [Fact]
    public void AnUnchangedWatchedFile_IsReadOnlyByTheRareHashSweep()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "same");
        int reads = h.Fs.ReadsOf(path);

        // Ten minutes of stat polls (every 2 s) read nothing; the sweep reads it once per interval.
        Assert.True(options.HashSweepInterval >= TimeSpan.FromMinutes(10));
        h.RunFor(options.HashSweepInterval - TimeSpan.FromSeconds(3));
        Assert.Equal(reads, h.Fs.ReadsOf(path));
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Equal(reads + 1, h.Fs.ReadsOf(path));
        Assert.Empty(h.Events);
    }

    [Fact]
    public void AProbe_IsOneRead_WithoutAStatBeforeOrAfter()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "v0");
        int stats = h.Fs.StatsOf(path);

        h.Fs.Write(path, "v1");
        h.Watchers.Changed(path);
        h.RunMs(100);

        Assert.Single(h.FileChanges);
        Assert.Equal(stats, h.Fs.StatsOf(path));
    }
}
