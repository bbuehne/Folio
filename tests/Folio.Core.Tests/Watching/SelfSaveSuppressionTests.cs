using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// Self-save suppression (SPEC 5.4, ADR 0341) against every watcher ordering we could think of: events before the write
/// finished, duplicates, late events, a genuine external write right after our save, failed and abandoned saves.
/// </summary>
public sealed class SelfSaveSuppressionTests
{
    [Fact]
    public void OwnSave_IsNotReported_AndBecomesTheKnownContent()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");

        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            h.Watchers.Changed(path);
            save.MarkWritten();
        }

        h.RunMs(500);
        Assert.Empty(h.Events);

        // Duplicate and late notifications of the same save, long after: still nothing.
        h.RunFor(TimeSpan.FromMinutes(5));
        h.Watchers.Changed(path);
        h.Watchers.Changed(path);
        h.RunMs(500);
        Assert.Empty(h.Events);
        Assert.False(h.SelfSaves.HasPending(path));
    }

    [Fact]
    public void ProbeDuringTheWrite_SeeingPartialContent_IsHeld_ThenNothingIsReported()
    {
        // An in-place write (hard-linked file, or a failed File.Replace) can be observed half written.
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine, complete"));

        h.Fs.Write(path, "mine, compl");
        h.Watchers.Changed(path);
        h.RunMs(500);
        Assert.Empty(h.Events); // Held, not reported as an external change.

        h.Fs.Write(path, "mine, complete");
        h.Watchers.Changed(path);
        h.RunMs(10);
        save.MarkWritten();
        save.Dispose();
        h.RunMs(500);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void EventsThatArriveOnlyAfterTheSaveCompleted_AreNotReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");

        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            save.MarkWritten();
        }

        h.RunMs(50); // Completion processed before any notification arrived.
        h.Watchers.Renamed(EngineHarness.P(".~a.md.0123456789ab.folio-tmp"), path);
        h.Watchers.Changed(path);
        h.RunMs(500);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void ExternalWriteRightAfterOurSave_BeforeTheCompletionIsProcessed_IsReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");

        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            h.Watchers.Changed(path);
            save.MarkWritten();
        }

        h.Fs.Write(path, "agent"); // Lands before the monitor ever probed.
        h.Watchers.Changed(path);
        h.RunMs(500);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("mine"), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash("agent"), change.Content!.Sha256);
    }

    [Fact]
    public void ExternalWriteAfterOurSaveWasObserved_IsReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            h.Watchers.Changed(path);
            h.RunMs(200); // Observed while in flight: matched and dropped.
            save.MarkWritten();
        }

        h.RunMs(10);
        h.Fs.Write(path, "agent");
        h.Watchers.Changed(path);
        h.RunMs(200);

        Assert.Equal(EngineHarness.Hash("agent"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void ExternalWriteOfOurExactBytesAfterTheSave_IsNotAChange()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            save.MarkWritten();
        }

        h.RunMs(200);
        h.Fs.Write(path, "mine");
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void ExternalWriteThatLandsWhileOurSaveIsInFlight_AndWinsTheRace_IsReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));

        h.Fs.Write(path, "mine");
        h.Watchers.Changed(path);
        h.Fs.Write(path, "agent"); // The agent replaced the file just after our replace.
        h.Watchers.Changed(path);
        h.RunMs(500);
        Assert.Empty(h.Events); // Held while our save is in flight.

        save.MarkWritten();
        save.Dispose();
        h.RunMs(10);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("mine"), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash("agent"), change.Content!.Sha256);
    }

    [Fact]
    public void FailedSave_ThatLeftTheFileUnchanged_ReportsNothing()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));

        h.Watchers.Changed(path); // E.g. the temp file creation touched the folder.
        h.RunMs(200);
        save.Dispose(); // Threw: never marked written.
        h.RunMs(200);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void FailedSave_WhoseBytesAreOnDiskAnyway_IsReported_NotSilentlyAccepted()
    {
        // The document still believes the old content is on disk, so the monitor must not take ours as known.
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));
        h.Fs.Write(path, "mine");
        save.Dispose();
        h.RunMs(200);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("mine"), change.Content!.Sha256);
    }

    [Fact]
    public void FailedSave_ThatLeftPartialContent_IsReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));
        h.Fs.Write(path, "mi");
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Empty(h.Events);

        save.Dispose();
        h.RunMs(10);
        Assert.Equal(EngineHarness.Hash("mi"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void AbandonedRegistration_ExpiresAfterTheInFlightTimeout_AndTheHeldChangeIsReported()
    {
        var options = new FileChangeMonitorOptions { SelfSaveInFlightTimeout = TimeSpan.FromSeconds(30) };
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration forgotten = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));

        h.Fs.Write(path, "agent");
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(29));
        Assert.Empty(h.Events);

        h.RunFor(TimeSpan.FromSeconds(2));
        Assert.Equal(EngineHarness.Hash("agent"), Assert.Single(h.FileChanges).Content!.Sha256);

        // The late completion of the expired registration changes nothing.
        forgotten.MarkWritten();
        forgotten.Dispose();
        h.RunMs(200);
        Assert.Single(h.FileChanges);
    }

    [Fact]
    public void TwoSavesInARow_ObservedOnlyAtTheEnd_ReportNothing()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration first = h.SelfSaves.Register(path, EngineHarness.Hash("first"));
        h.Fs.Write(path, "first");
        first.MarkWritten();
        first.Dispose();
        SelfSaveRegistration second = h.SelfSaves.Register(path, EngineHarness.Hash("second"));
        h.Fs.Write(path, "second");
        h.Watchers.Changed(path);
        h.Watchers.Changed(path);
        second.MarkWritten();
        second.Dispose();

        h.RunMs(500);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void DeletionObservedWhileOurSaveIsInFlight_IsHeld()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash("mine"));
        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(1000);
        Assert.Empty(h.Events);

        h.Fs.Write(path, "mine");
        save.MarkWritten();
        save.Dispose();
        h.RunMs(200);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void SaveOfAnotherPath_DoesNotAffectThisOne()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        using SelfSaveRegistration other = h.SelfSaves.Register(EngineHarness.P("b.md"), EngineHarness.Hash("agent"));

        h.Fs.Write(path, "agent");
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Single(h.FileChanges);
    }

    [Fact]
    public void Registration_IsKeyedCaseInsensitively_LikeWindowsPaths()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "before");
        using (SelfSaveRegistration save = h.SelfSaves.Register(path.ToUpperInvariant(), EngineHarness.Hash("mine")))
        {
            h.Fs.Write(path, "mine");
            h.Watchers.Changed(path);
            save.MarkWritten();
        }

        h.RunMs(500);
        Assert.Empty(h.Events);
    }
}
