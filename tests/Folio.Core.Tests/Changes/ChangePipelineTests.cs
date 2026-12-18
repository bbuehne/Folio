using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Tests.Watching;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Changes;

/// <summary>
/// The monitor engine (fake file system, watchers and clock) feeding one document's state machine, as the app wires them:
/// what an open document ends up showing after the save patterns agents and editors use (SPEC 5.4, ADR 0343 to 0346).
/// </summary>
internal sealed class Pipeline : IDisposable
{
    private int _handled;

    public Pipeline(string text, bool autoReload = true)
    {
        Path = H.OpenWatched("doc.md", text);
        Buffer = DiskContent.FromBytes(Path, Encoding.UTF8.GetBytes(text)).Document!;
        Machine = new DocumentChangeStateMachine(Path, EngineHarness.Hash(text), autoReload ? WatchMode.Live : WatchMode.Monitored, time: H.Time);
    }

    public EngineHarness H { get; } = new();

    public string Path { get; }

    public DocumentChangeStateMachine Machine { get; }

    public TextDocument Buffer { get; private set; }

    public bool Dirty { get; set; }

    public List<string> Reloaded { get; } = [];

    public List<FileChange> Seen { get; } = [];

    public BufferState State => new(Buffer, Dirty);

    public void Write(string text)
    {
        H.Fs.Write(Path, text);
        H.Watchers.Changed(Path);
    }

    public void Type(string text)
    {
        Buffer = DiskContent.FromBytes(Path, Encoding.UTF8.GetBytes(text)).Document!;
        Dirty = true;
        Run(Machine.OnBufferChanged(State));
    }

    /// <summary>Folio saves <paramref name="text"/> through the self-save registry, like DocumentFile.SaveAsync does.</summary>
    public void Save(string text)
    {
        using (SelfSaveRegistration save = H.SelfSaves.Register(Path, EngineHarness.Hash(text)))
        {
            H.Fs.Write(Path, text);
            H.Watchers.Changed(Path);
            save.MarkWritten();
        }

        DiskContent saved = DiskContent.FromBytes(Path, Encoding.UTF8.GetBytes(text));
        Buffer = saved.Document!;
        Dirty = false;
        Run(Machine.OnSynced(saved.Disk));
    }

    /// <summary>Moves the fake clock forward, stopping at every due time of the engine and of the machine.</summary>
    public void RunFor(TimeSpan span)
    {
        DateTimeOffset target = H.Time.GetUtcNow() + span;
        for (int steps = 0; ; steps++)
        {
            Assert.True(steps < 100_000, "Work kept coming due without progress.");
            H.Pump();
            Drain();
            Run(Machine.ProcessDue(State));
            DateTimeOffset? next = Min(H.Engine.NextDue, Machine.NextDue);
            if (next is null || next > target)
            {
                H.Time.SetUtcNow(target);
                H.Pump();
                Drain();
                Run(Machine.ProcessDue(State));
                return;
            }

            if (next > H.Time.GetUtcNow())
            {
                H.Time.SetUtcNow(next.Value);
            }
        }
    }

    public void RunMs(int milliseconds) => RunFor(TimeSpan.FromMilliseconds(milliseconds));

    public void Dispose() => H.Dispose();

    private static DateTimeOffset? Min(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : a < b ? a : b;

    private void Drain()
    {
        while (_handled < H.Events.Count)
        {
            if (H.Events[_handled++] is FileChange change)
            {
                Seen.Add(change);
                DiskContent? content = change.Content is { } snapshot ? DiskContent.Decode(change.Path, snapshot) : null;
                Run(Machine.OnFileChange(change, content, State));
            }
        }
    }

    private void Run(IReadOnlyList<DocumentChangeEffect> effects)
    {
        foreach (DocumentChangeEffect effect in effects)
        {
            switch (effect)
            {
                case ReloadRequested reload:
                    // Applied at once, like the host when no keystroke races it (that race has its own tests).
                    Buffer = reload.Content.Document!;
                    Dirty = false;
                    Reloaded.Add(Buffer.Text);
                    Run(Machine.OnReloadCompleted(ReloadOutcome.Applied, State));
                    break;
                case DiskAdopted adopted:
                    Buffer = Buffer.WithDisk(adopted.Content.Disk);
                    Dirty = false;
                    break;
            }
        }
    }
}

public sealed class ChangePipelineTests
{
    [Fact]
    public void Burst_Of100WritesInOneSecond_LandsOnTheLastContent_WithAtMostAFewReloads()
    {
        using var p = new Pipeline("v0\n");
        for (int i = 1; i <= 100; i++)
        {
            p.Write($"v{i}\n");
            p.RunMs(10);
        }

        p.RunMs(2000);
        Assert.Equal("v100\n", p.Buffer.Text);
        Assert.Equal("v100\n", p.Reloaded[^1]);
        Assert.InRange(p.Reloaded.Count, 1, 6); // Coalesced by the monitor, then rate-limited per document.
        Assert.Null(p.Machine.Notice);
    }

    [Fact]
    public void TempThenRename_ReloadsOnce()
    {
        using var p = new Pipeline("one\n");
        string temp = p.Path + ".tmp";
        p.H.Fs.Write(temp, "two\n");
        p.H.Watchers.Created(temp);
        p.H.Fs.Rename(temp, p.Path);
        p.H.Watchers.Renamed(temp, p.Path);
        p.RunMs(2000);

        Assert.Equal(["two\n"], p.Reloaded);
        Assert.Null(p.Machine.Notice);
    }

    [Fact]
    public void FileReplace_ReloadsOnce()
    {
        using var p = new Pipeline("one\n");
        string replacement = p.Path + ".new";
        string backup = p.Path + ".bak";
        p.H.Fs.Write(replacement, "two\n");
        p.H.Watchers.Created(replacement);
        p.H.Fs.Rename(p.Path, backup);
        p.H.Watchers.Renamed(p.Path, backup);
        p.H.Fs.Rename(replacement, p.Path);
        p.H.Watchers.Renamed(replacement, p.Path);
        p.H.Fs.Delete(backup);
        p.H.Watchers.Deleted(backup);
        p.RunMs(2000);

        Assert.Equal(["two\n"], p.Reloaded);
        Assert.Null(p.Machine.Notice);
    }

    [Fact]
    public void DeleteThenCreate_Quickly_IsAModification()
    {
        using var p = new Pipeline("one\n");
        p.H.Fs.Delete(p.Path);
        p.H.Watchers.Deleted(p.Path);
        p.RunMs(100);
        p.H.Fs.Write(p.Path, "two\n");
        p.H.Watchers.Created(p.Path);
        p.RunMs(5000);

        Assert.Equal(["two\n"], p.Reloaded);
        Assert.Null(p.Machine.Notice);
    }

    [Fact]
    public void DeleteThenCreate_InsideTheGracePeriod_IsAModification()
    {
        using var p = new Pipeline("one\n");
        p.H.Fs.Delete(p.Path);
        p.H.Watchers.Deleted(p.Path);
        p.RunMs(2000); // The monitor reported Deleted; the machine is in its grace period.
        Assert.Contains(p.Seen, c => c.Kind == FileChangeKind.Deleted);
        Assert.Null(p.Machine.Notice);

        p.H.Fs.Write(p.Path, "two\n");
        p.H.Watchers.Created(p.Path);
        p.RunMs(5000);

        Assert.Equal(["two\n"], p.Reloaded);
        Assert.Null(p.Machine.Notice);
    }

    [Fact]
    public void DeleteThenCreate_AfterTheGracePeriod_ShowsDeleted_ThenTheNewContent()
    {
        using var p = new Pipeline("one\n");
        p.H.Fs.Delete(p.Path);
        p.H.Watchers.Deleted(p.Path);
        p.RunMs(5000);
        Assert.Equal(ExternalChangeKind.Deleted, p.Machine.Notice!.Kind);
        Assert.Equal("one\n", p.Buffer.Text);

        p.H.Fs.Write(p.Path, "two\n");
        p.H.Watchers.Created(p.Path);
        p.RunMs(5000);
        Assert.Null(p.Machine.Notice);
        Assert.Equal("two\n", p.Buffer.Text);
    }

    [Fact]
    public void RenamedAway_ShowsDeleted_WithTheNewName()
    {
        using var p = new Pipeline("one\n");
        string moved = EngineHarness.P("moved.md");
        p.H.Fs.Rename(p.Path, moved);
        p.H.Watchers.Renamed(p.Path, moved);
        p.RunMs(5000);

        ExternalChangeNotice notice = p.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Deleted, notice.Kind);
        Assert.Equal(moved, notice.RenamedTo);
    }

    [Fact]
    public void Overflow_Rescan_FindsAChangeThatHadNoEvent()
    {
        using var p = new Pipeline("one\n");
        p.H.Fs.Write(p.Path, "two\n"); // The notification was lost in the overflow.
        p.H.Watchers.Error(EngineHarness.Dir, overflow: true);
        p.RunMs(5000);

        Assert.Equal(["two\n"], p.Reloaded);
    }

    [Fact]
    public void OwnSave_RaisesNothing_ButAnExternalWriteRightAfterIsReloaded()
    {
        using var p = new Pipeline("one\n");
        p.Type("mine\n");
        p.Save("mine\n");
        p.RunMs(1000);
        Assert.Empty(p.Seen);
        Assert.Null(p.Machine.Notice);

        p.Write("theirs\n");
        p.RunMs(1000);
        Assert.Equal(["theirs\n"], p.Reloaded);
    }

    [Fact]
    public void ExternalWriteImmediatelyAfterOurSave_IsNotLost()
    {
        using var p = new Pipeline("one\n");
        p.Type("mine\n");
        p.Save("mine\n");
        p.Write("theirs\n"); // Before the monitor processed our save's notification.
        p.RunMs(2000);

        Assert.Equal("theirs\n", p.Buffer.Text);
    }

    [Fact]
    public void DirtyBuffer_IsNeverReloaded_ThroughTheMonitor()
    {
        using var p = new Pipeline("one\n");
        p.Type("mine\n");
        for (int i = 0; i < 10; i++)
        {
            p.Write($"theirs {i}\n");
            p.RunMs(300);
        }

        p.RunMs(5000);
        Assert.Empty(p.Reloaded);
        Assert.Equal("mine\n", p.Buffer.Text);
        Assert.Equal(ExternalChangeKind.Diverged, p.Machine.Notice!.Kind);
        Assert.Equal("theirs 9\n", p.Machine.Notice.Disk!.Document!.Text);
    }

    [Fact]
    public void LineEndingOnlyRewrite_OfADirtyBuffer_SaysSo()
    {
        using var p = new Pipeline("a\nb\n");
        p.Type("a\nb\n");
        p.Write("a\r\nb\r\n");
        p.RunMs(2000);

        Assert.Equal(ExternalChangeKind.LineEndingsOnly, p.Machine.Notice!.Kind);
        Assert.Empty(p.Reloaded);
    }

    [Fact]
    public void WriteOfWhatTheBufferHolds_LeavesItClean_WithoutANotice()
    {
        using var p = new Pipeline("one\n");
        p.Type("two\n");
        p.Write("two\n");
        p.RunMs(2000);

        Assert.False(p.Dirty);
        Assert.Null(p.Machine.Notice);
        Assert.Equal(EngineHarness.Hash("two\n"), p.Machine.LastSeenSha256);
    }

    [Fact]
    public void LockedFile_IsUnreadable_ThenReloadedWhenFreed()
    {
        using var p = new Pipeline("one\n");
        p.H.Fs.Write(p.Path, "two\n");
        p.H.Fs.LockFor(p.Path, 1000);
        p.H.Watchers.Changed(p.Path);
        p.RunFor(TimeSpan.FromSeconds(10));
        Assert.Equal(ExternalChangeKind.Unreadable, p.Machine.Notice!.Kind);

        p.H.Fs.LockFor(p.Path, 0);
        p.RunFor(TimeSpan.FromSeconds(30));
        Assert.Equal("two\n", p.Buffer.Text);
        Assert.Null(p.Machine.Notice);
    }
}
