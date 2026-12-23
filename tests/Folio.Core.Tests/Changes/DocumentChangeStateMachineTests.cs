using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Changes;

/// <summary>A document's buffer and its state machine on a fake clock, with a host that records effects.</summary>
internal sealed class MachineHarness
{
    public static readonly string Path = Here(@"C:\work\a.md");

    public MachineHarness(string initial, WatchMode mode = WatchMode.Live, DocumentChangeOptions? options = null, bool diverged = false)
    {
        Buffer = Disk(initial).Document!;
        Machine = new DocumentChangeStateMachine(Path, Buffer.Disk!.Sha256, mode, diverged, Time, options);
    }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    public DocumentChangeStateMachine Machine { get; }

    public TextDocument Buffer { get; set; }

    public bool Dirty { get; set; }

    public List<DocumentChangeEffect> Effects { get; } = [];

    /// <summary>When set, a requested automatic reload is applied (and reported) by the harness at once.</summary>
    public bool AutoApply { get; set; } = true;

    public List<string> Reloaded { get; } = [];

    public BufferState State => new(Buffer, Dirty);

    public IEnumerable<ReloadRequested> Reloads => Effects.OfType<ReloadRequested>();

    public static DiskContent Disk(string text) => DiskContent.FromBytes(Path, Encoding.UTF8.GetBytes(text));

    public static DiskContent Disk(byte[] bytes) => DiskContent.FromBytes(Path, bytes);

    public void Changed(DiskContent content) =>
        Run(Machine.OnFileChange(new FileChange(Time.GetUtcNow(), Path, FileChangeKind.Changed, null, null), content, State));

    public void Changed(string text) => Changed(Disk(text));

    public void Reappeared(string text) =>
        Run(Machine.OnFileChange(new FileChange(Time.GetUtcNow(), Path, FileChangeKind.Reappeared, null, null), Disk(text), State));

    public void Deleted(string? renamedTo = null) =>
        Run(Machine.OnFileChange(new FileChange(Time.GetUtcNow(), Path, FileChangeKind.Deleted, null, null, renamedTo), null, State));

    public void Unreadable(string error) =>
        Run(Machine.OnFileChange(new FileChange(Time.GetUtcNow(), Path, FileChangeKind.Unreadable, null, null, Error: error), null, State));

    /// <summary>The user typed: the buffer differs from its baseline.</summary>
    public void Type(string text)
    {
        Buffer = Disk(text).Document!;
        Dirty = true;
        Run(Machine.OnBufferChanged(State));
    }

    /// <summary>Moves the clock forward, running the machine at every due time on the way (like the host's timer).</summary>
    public void RunFor(TimeSpan span)
    {
        DateTimeOffset target = Time.GetUtcNow() + span;
        for (int steps = 0; ; steps++)
        {
            Assert.True(steps < 10_000, "The machine kept reporting work due without making progress.");
            DateTimeOffset? next = Machine.NextDue;
            if (next is null || next > target)
            {
                Time.SetUtcNow(target);
                return;
            }

            if (next > Time.GetUtcNow())
            {
                Time.SetUtcNow(next.Value);
            }

            Run(Machine.ProcessDue(State));
        }
    }

    public void RunMs(int milliseconds) => RunFor(TimeSpan.FromMilliseconds(milliseconds));

    public void Run(IReadOnlyList<DocumentChangeEffect> effects)
    {
        foreach (DocumentChangeEffect effect in effects)
        {
            Effects.Add(effect);
            switch (effect)
            {
                case ReloadRequested reload when AutoApply || reload.IsExplicit:
                    Complete(reload);
                    break;
                case DiskAdopted adopted:
                    Buffer = Buffer.WithDisk(adopted.Content.Disk);
                    Dirty = false;
                    break;
            }
        }
    }

    /// <summary>Applies <paramref name="reload"/> like the host does when the buffer is still clean (or the reload is explicit).</summary>
    public void Complete(ReloadRequested reload)
    {
        if (Dirty && !reload.IsExplicit)
        {
            Run(Machine.OnReloadCompleted(ReloadOutcome.BufferDirty, State));
            return;
        }

        Buffer = reload.Content.Document!;
        Dirty = false;
        Reloaded.Add(Buffer.Text);
        Run(Machine.OnReloadCompleted(ReloadOutcome.Applied, State));
    }
}

/// <summary>The per-document change state machine (SPEC 5.4, ADR 0343 to 0347) on a fake clock: every rule in isolation.</summary>
public sealed class DocumentChangeStateMachineTests
{
    [Fact]
    public void CleanBuffer_WithAutoReload_IsReloaded_WithoutANotice()
    {
        var h = new MachineHarness("one\n");
        h.Changed("two\n");

        Assert.Equal(["two\n"], h.Reloaded);
        Assert.Null(h.Machine.Notice);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
        Assert.Equal(MachineHarness.Disk("two\n").Disk.Sha256, h.Machine.LastSeenSha256);
    }

    [Fact]
    public void Burst_Of100WritesInOneSecond_LandsOnTheLastContent_WithAFewReloadsPerSecond()
    {
        var h = new MachineHarness("v0\n");
        for (int i = 1; i <= 100; i++)
        {
            h.Changed($"v{i}\n");
            h.RunMs(10);
        }

        h.RunMs(1000);
        Assert.Equal("v100\n", h.Buffer.Text);
        Assert.Equal("v100\n", h.Reloaded[^1]);

        // 1 s of writes plus the trailing interval: at most one reload per 250 ms, plus the first one at once.
        Assert.InRange(h.Reloaded.Count, 2, 6);
        Assert.Equal(h.Reloaded.Count, h.Machine.ReloadsRequested);
        Assert.Null(h.Machine.NextDue);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void ContentArrivingWhileAReloadRuns_IsReloadedAfterIt()
    {
        var h = new MachineHarness("v0\n") { AutoApply = false };
        h.Changed("v1\n");
        ReloadRequested first = Assert.Single(h.Reloads);
        Assert.True(h.Machine.IsReloadInFlight);

        h.Changed("v2\n");
        Assert.Single(h.Reloads); // Not a second reload while the first runs.

        h.AutoApply = true;
        h.Complete(first);
        Assert.Equal("v1\n", h.Buffer.Text);

        h.RunMs(300); // The next one waits out the interval.
        Assert.Equal("v2\n", h.Buffer.Text);
        Assert.Equal(2, h.Machine.ReloadsRequested);
    }

    [Fact]
    public void CleanBuffer_WithAutoReloadOff_ShowsChangedOnDisk_WithReloadAndShowChanges()
    {
        var h = new MachineHarness("one\n", mode: WatchMode.Monitored);
        h.Changed("two\n");

        Assert.Empty(h.Reloads);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, notice.Kind);
        Assert.True(notice.Allows(ExternalChangeActions.Reload));
        Assert.True(notice.Allows(ExternalChangeActions.ShowChanges));
        Assert.Equal("two\n", notice.Disk!.Document!.Text);
        Assert.True(h.Machine.IsMarked);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);

        h.Run(h.Machine.Reload());
        Assert.Equal("two\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void SwitchingMonitoredToLive_ReloadsACleanBufferThatHasANotice()
    {
        // Was "turning the global auto-reload setting on"; the per-tab watch mode replaced it (ADR 0838).
        var h = new MachineHarness("one\n", mode: WatchMode.Monitored);
        h.Changed("two\n");
        Assert.NotNull(h.Machine.Notice);

        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));
        Assert.Equal("two\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void DirtyBuffer_IsNeverReloaded_AndShowsDiverged()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        for (int i = 0; i < 20; i++)
        {
            h.Changed($"theirs {i}\n");
            h.RunMs(100);
        }

        h.RunFor(TimeSpan.FromMinutes(1));
        Assert.Empty(h.Reloads);
        Assert.Equal("mine\n", h.Buffer.Text);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Diverged, notice.Kind);
        Assert.Equal(ExternalChangeActions.ShowChanges | ExternalChangeActions.Reload | ExternalChangeActions.KeepMine, notice.Actions);
        Assert.Equal("theirs 19\n", notice.Disk!.Document!.Text);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void KeepMine_ClearsTheNotice_AndTheNextSaveStillAsks_UntilSaved()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        h.Changed("theirs\n");

        h.Run(h.Machine.KeepMine());
        Assert.Null(h.Machine.Notice);
        Assert.True(h.Machine.IsDiverged);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);

        // Another external write while diverged: a notice again, never a reload, even though the buffer is "clean" now.
        h.Dirty = false;
        h.Changed("theirs again\n");
        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        h.Run(h.Machine.KeepMine());

        // The save (which asked and was confirmed) syncs buffer and file.
        DiskContent saved = MachineHarness.Disk("mine\n");
        h.Run(h.Machine.OnSynced(saved.Disk));
        Assert.False(h.Machine.IsDiverged);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
        Assert.Equal(saved.Disk.Sha256, h.Machine.LastSeenSha256);

        h.Changed("later\n");
        Assert.Equal("later\n", h.Buffer.Text); // Back to normal: clean buffers reload.
    }

    [Fact]
    public void ExplicitReload_OfADivergedBuffer_ReplacesIt()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        h.Changed("theirs\n");

        h.Run(h.Machine.Reload());
        Assert.Equal("theirs\n", h.Buffer.Text);
        Assert.False(h.Dirty);
        Assert.Null(h.Machine.Notice);
        Assert.False(h.Machine.IsDiverged);
    }

    [Fact]
    public void ExplicitReload_OvertakenByAnEditAfterTheConfirmation_KeepsTheEdit_AndTheNoticeSaysWhy()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        h.Changed("theirs\n");

        // Not through Run: the host has not applied the explicit reload yet when the user types again (ADR 0511).
        ReloadRequested reload = Assert.Single(h.Machine.Reload().OfType<ReloadRequested>());
        Assert.True(reload.IsExplicit);
        h.Buffer = MachineHarness.Disk("mine, and more\n").Document!;
        h.Run(h.Machine.OnReloadCompleted(ReloadOutcome.BufferDirty, h.State));

        Assert.Equal("mine, and more\n", h.Buffer.Text);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Diverged, notice.Kind);
        Assert.Equal(DocumentChangeStateMachine.ExplicitReloadOvertakenDetail, notice.Detail);
        Assert.True(notice.Allows(ExternalChangeActions.Reload));
        Assert.False(h.Machine.IsReloadInFlight);
    }

    [Fact]
    public void ReloadRacingAKeystroke_IsAbandoned_AndTheDocumentBecomesDiverged()
    {
        var h = new MachineHarness("one\n") { AutoApply = false };
        h.Changed("theirs\n");
        ReloadRequested reload = Assert.Single(h.Reloads);

        // The user typed before the reload could be applied: the host reports BufferDirty and keeps the text.
        h.Buffer = MachineHarness.Disk("one plus typing\n").Document!;
        h.Dirty = true;
        h.Run(h.Machine.OnReloadCompleted(ReloadOutcome.BufferDirty, h.State));

        Assert.Equal("one plus typing\n", h.Buffer.Text);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        Assert.Same(reload.Content, h.Machine.Notice.Disk);
        Assert.False(h.Machine.IsReloadInFlight);
    }

    [Fact]
    public void KeystrokeBeforeARateLimitedReload_AbandonsIt()
    {
        var h = new MachineHarness("v0\n");
        h.Changed("v1\n"); // Reloaded at once.
        h.Changed("v2\n"); // Waits for the interval.
        Assert.NotNull(h.Machine.NextDue);

        h.Type("v1 plus typing\n");
        Assert.Null(h.Machine.NextDue);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);

        h.RunMs(1000);
        Assert.Equal("v1 plus typing\n", h.Buffer.Text);
        Assert.Equal(1, h.Machine.ReloadsRequested);
    }

    [Fact]
    public void BusyReload_IsRetried_ThenANoticeIsShown()
    {
        var options = new DocumentChangeOptions { MaxReloadRetries = 2 };
        var h = new MachineHarness("one\n", options: options) { AutoApply = false };
        h.Changed("two\n");
        for (int i = 0; i < 3; i++)
        {
            ReloadRequested reload = h.Reloads.Last();
            h.Run(h.Machine.OnReloadCompleted(ReloadOutcome.Busy, h.State));
            h.RunMs(300);
            Assert.Equal(i < 2 ? i + 2 : 3, h.Machine.ReloadsRequested);
            Assert.Same(reload.Content, h.Reloads.Last().Content);
        }

        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        Assert.Contains("could not reload", h.Machine.Notice.Detail, StringComparison.Ordinal);
        Assert.Equal("one\n", h.Buffer.Text);
    }

    [Fact]
    public void DiskEqualToTheBuffer_AdoptsTheNewDiskState_WithoutANotice()
    {
        var h = new MachineHarness("one\n");
        h.Type("two\n");
        Assert.True(h.Dirty);

        h.Changed("two\n"); // An agent wrote exactly what the user typed.
        DiskAdopted adopted = Assert.Single(h.Effects.OfType<DiskAdopted>());
        Assert.Equal(MachineHarness.Disk("two\n").Disk.Sha256, adopted.Content.Disk.Sha256);
        Assert.False(h.Dirty);
        Assert.Null(h.Machine.Notice);
        Assert.Empty(h.Reloads);
    }

    [Fact]
    public void TypingWhatIsOnDisk_ClearsADivergedNotice()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        h.Changed("theirs\n");
        Assert.NotNull(h.Machine.Notice);

        h.Type("theirs\n");
        Assert.Null(h.Machine.Notice);
        Assert.Single(h.Effects.OfType<DiskAdopted>());
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void LineEndingOnlyChange_OfADirtyBuffer_SaysSo()
    {
        var h = new MachineHarness("a\nb\n");
        h.Type("a\nb\n"); // Same text, but the user edited (undo history etc.): treat as dirty.
        h.Dirty = true;
        h.Changed("a\r\nb\r\n");

        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.LineEndingsOnly, notice.Kind);
        Assert.Equal(ExternalChangeActions.Reload | ExternalChangeActions.KeepMine, notice.Actions);
        Assert.Contains("line endings", notice.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CRLF", notice.Detail, StringComparison.Ordinal);
        Assert.Empty(h.Reloads);
    }

    [Fact]
    public void LineEndingOnlyChange_WithAutoReloadOff_IsALineEndingsNotice()
    {
        var h = new MachineHarness("a\nb\n", mode: WatchMode.Monitored);
        h.Changed("a\r\nb\r\n");
        Assert.Equal(ExternalChangeKind.LineEndingsOnly, h.Machine.Notice!.Kind);

        h.Run(h.Machine.Reload());
        Assert.Equal("a\r\nb\r\n", h.Buffer.Text);
    }

    [Fact]
    public void LineEndingOnlyChange_OfACleanBuffer_IsReloaded()
    {
        var h = new MachineHarness("a\nb\n");
        h.Changed("a\r\nb\r\n");
        Assert.Equal("a\r\nb\r\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void LossyContent_IsNotReloadedOverAnEditableBuffer()
    {
        var h = new MachineHarness("one\n");
        byte[] lossy = [0xEF, 0xBB, 0xBF, (byte)'a', 0xFF, (byte)'\n'];
        h.Changed(MachineHarness.Disk(lossy));

        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        Assert.Contains("read-only", h.Machine.Notice.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void BinaryContent_IsUnreadable()
    {
        var h = new MachineHarness("one\n");
        h.Changed(MachineHarness.Disk([0x00, 0x01, 0x02, 0x00, 0xFF]));

        Assert.Empty(h.Reloads);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Unreadable, notice.Kind);
        Assert.Equal(ExternalChangeActions.Dismiss, notice.Actions);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);

        h.Run(h.Machine.Dismiss());
        Assert.Null(h.Machine.Notice);
        Assert.True(h.Machine.IsDiverged); // The file still differs: the next save asks.
    }

    [Fact]
    public void UnreadableFile_ShowsANotice_UntilItCanBeRead()
    {
        var h = new MachineHarness("one\n");
        h.Unreadable("The process cannot access the file.");
        Assert.Equal(ExternalChangeKind.Unreadable, h.Machine.Notice!.Kind);
        Assert.Contains("cannot access", h.Machine.Notice.Detail, StringComparison.Ordinal);
        Assert.True(h.Machine.RequiresOverwriteConfirmation); // it changed and nobody knows to what: a save asks (ADR 0853)

        h.Changed("two\n");
        Assert.Equal("two\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
    }

    [Theory]
    [InlineData(ReloadOutcome.BufferDirty)]
    [InlineData(ReloadOutcome.Busy)]
    [InlineData(ReloadOutcome.Failed)]
    public void AReloadThatEndsAfterASave_IsNotRetriedWithContentTheSaveReplaced(ReloadOutcome outcome)
    {
        var h = new MachineHarness("one\n") { AutoApply = false };
        h.Changed("two\n");
        Assert.True(h.Machine.IsReloadInFlight);

        h.Type("mine\n");
        h.Run(h.Machine.OnSynced(MachineHarness.Disk("mine\n").Disk)); // saved while the reload was still running
        h.Dirty = false;
        h.Run(h.Machine.OnReloadCompleted(outcome, h.State));
        h.RunFor(TimeSpan.FromSeconds(10));

        Assert.Single(h.Reloads);
        Assert.Null(h.Machine.Notice);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void Deleted_ThenReappearedWithinTheGracePeriod_IsAModification()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        Assert.True(h.Machine.RequiresOverwriteConfirmation); // No autosave recreates it meanwhile.
        h.RunMs(2000);
        Assert.Null(h.Machine.Notice);

        h.Reappeared("two\n");
        h.RunFor(TimeSpan.FromSeconds(10));
        Assert.Equal("two\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void Deleted_AndNotBack_ShowsTheDeletedNotice_AfterTheGracePeriod()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        h.RunMs(2999);
        Assert.Null(h.Machine.Notice);

        h.RunMs(1);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Deleted, notice.Kind);
        Assert.Equal(ExternalChangeActions.KeepOpenAsUnsaved | ExternalChangeActions.Close, notice.Actions);
        Assert.Equal("\"a.md\" was deleted.", notice.Detail);
        Assert.Equal("one\n", h.Buffer.Text);

        h.Run(h.Machine.KeepOpenAsUnsaved());
        Assert.Null(h.Machine.Notice);
        Assert.True(h.Machine.IsDetached);
    }

    [Fact]
    public void RenamedAway_IsHandledLikeDeleted_AndNamesTheNewFile()
    {
        var h = new MachineHarness("one\n");
        h.Deleted(renamedTo: Here(@"C:\work\b.md"));
        h.RunMs(3000);
        ExternalChangeNotice notice = h.Machine.Notice!;
        Assert.Equal(ExternalChangeKind.Deleted, notice.Kind);
        Assert.Equal(Here(@"C:\work\b.md"), notice.RenamedTo);
        Assert.Contains("renamed to \"b.md\"", notice.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ReappearedAfterTheGracePeriod_ReplacesTheDeletedNotice()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        h.RunMs(5000);
        Assert.Equal(ExternalChangeKind.Deleted, h.Machine.Notice!.Kind);

        h.Reappeared("one\n"); // Same content back: nothing to do.
        Assert.Null(h.Machine.Notice);
        Assert.Empty(h.Reloads);
    }

    [Fact]
    public void KeptOpenAsUnsaved_ThenTheFileReappears_IsNotReloadedOverTheBuffer()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        h.RunMs(5000);
        h.Run(h.Machine.KeepOpenAsUnsaved());
        h.Dirty = true; // The host marks the buffer unsaved.

        h.Reappeared("theirs\n");
        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
    }

    [Fact]
    public void DeletedWhileDirty_KeepsTheBuffer()
    {
        var h = new MachineHarness("one\n");
        h.Type("mine\n");
        h.Deleted();
        h.RunMs(5000);
        Assert.Equal(ExternalChangeKind.Deleted, h.Machine.Notice!.Kind);
        Assert.Equal("mine\n", h.Buffer.Text);
    }

    [Fact]
    public void Synced_ClearsEverything()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        DiskContent saved = MachineHarness.Disk("one\n");
        h.Run(h.Machine.OnSynced(saved.Disk)); // The user saved: the file exists again.
        Assert.Null(h.Machine.NextDue);
        h.RunMs(5000);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void RestoredDivergedTab_IsNeverReloaded()
    {
        var h = new MachineHarness("mine\n", diverged: true);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);
        h.Changed("theirs\n");
        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
    }

    [Fact]
    public void MarkDiverged_TurnsTheSaveRuleOn()
    {
        var h = new MachineHarness("one\n");
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
        h.Machine.MarkDiverged();
        Assert.True(h.Machine.RequiresOverwriteConfirmation);
    }

    [Fact]
    public void ActionsTheNoticeDoesNotOffer_DoNothing()
    {
        var h = new MachineHarness("one\n");
        Assert.Empty(h.Machine.Reload());
        Assert.Empty(h.Machine.KeepMine());
        Assert.Empty(h.Machine.KeepOpenAsUnsaved());
        Assert.Empty(h.Machine.Dismiss());

        h.Deleted();
        h.RunMs(5000);
        Assert.Empty(h.Machine.Reload());
        Assert.Empty(h.Machine.KeepMine());
        Assert.Equal(ExternalChangeKind.Deleted, h.Machine.Notice!.Kind);
    }

    [Fact]
    public void Options_AreValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentChangeStateMachine(MachineHarness.Path, null, WatchMode.Live, options: new DocumentChangeOptions { MinReloadInterval = TimeSpan.FromSeconds(-1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentChangeStateMachine(MachineHarness.Path, null, WatchMode.Live, options: new DocumentChangeOptions { MaxReloadRetries = -1 }));
        Assert.Throws<ArgumentException>(() => new DocumentChangeStateMachine(" ", null, WatchMode.Live));
    }
}
