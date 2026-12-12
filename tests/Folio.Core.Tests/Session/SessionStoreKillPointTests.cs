using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>
/// folio-8gx.12: a hard kill (or power cut) may land between any two steps of a session write. Each scenario writes a
/// "before" state completely, then makes one user-level change (edit, save, close with discard, Save As) and kills the
/// write at every step in turn (k = 0, 1, 2, ... until the write completes without reaching step k). After each kill a
/// fresh store restores, and the outcome must be exactly the state before the change (kill before the session commit)
/// or exactly the state after it (kill at or after the commit), never a mix, never stale text over a saved file, never
/// unsaved text hidden while its buffer file exists. The restored state is then written by a "next start" and restored
/// again, so cleanup never deletes recoverable text.
/// </summary>
public sealed class SessionStoreKillPointTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>How the write under test runs.</summary>
    public enum WritePath
    {
        /// <summary>The debounced background write / <see cref="SessionStore.FlushAsync"/>.</summary>
        Flush,

        /// <summary>The crash handler's <see cref="SessionStore.FlushForCrash"/> (no cleanup).</summary>
        CrashFlush,
    }

    // ---- what a tab should restore as ----

    private abstract record Expect;

    private sealed record ExpectClean(string Path) : Expect;

    private sealed record ExpectDirty(TextDocument Document, DiskChange Change) : Expect;

    private sealed record ExpectAbsent : Expect;

    /// <summary>One scenario: <see cref="Before"/> is fully written, then the user does something (already done to the
    /// user's files by <see cref="Arrange"/>) and <see cref="After"/> is the snapshot whose write is killed.</summary>
    private sealed record Scenario(
        SessionSnapshot Before,
        SessionSnapshot After,
        IReadOnlyDictionary<string, Expect> ExpectBefore,
        IReadOnlyDictionary<string, Expect> ExpectAfter);

    // ---- scenarios ----

    private static async Task<Scenario> CleanToDirty(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\r\n");
        TextDocument v1 = Edit(a, "unsaved ");
        return new Scenario(
            OneWindow(Tab("t", a, false)),
            OneWindow(Tab("t", v1, true)),
            Map(("t", new ExpectClean(a.Disk!.Path))),
            Map(("t", new ExpectDirty(v1, DiskChange.Unchanged))));
    }

    private static async Task<Scenario> FurtherEdits(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "one ");
        TextDocument v2 = Edit(v1, "two ");
        return new Scenario(
            OneWindow(Tab("t", v1, true)),
            OneWindow(Tab("t", v2, true)),
            Map(("t", new ExpectDirty(v1, DiskChange.Unchanged))),
            Map(("t", new ExpectDirty(v2, DiskChange.Unchanged))));
    }

    /// <summary>The user saves exactly the buffer: the file then holds that text, so it must never come back as unsaved.</summary>
    private static async Task<Scenario> SaveTheFile(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "saved ");
        string path = a.Disk!.Path;
        await File.WriteAllBytesAsync(path, DocumentCodec.Encode(v1).Bytes.ToArray(), Ct);
        TextDocument saved = await TempSessionDir.LoadAsync(path);
        return new Scenario(
            OneWindow(Tab("t", v1, true)),
            OneWindow(Tab("t", saved, false)),
            Map(("t", new ExpectClean(path))), // the file holds the buffer's text: nothing is unsaved
            Map(("t", new ExpectClean(path))));
    }

    /// <summary>
    /// The user keeps typing and saves before the debounced write ran: the last committed session still holds the older
    /// buffer. A kill before the new commit restores that older text as unsaved, flagged as changed on disk (saving asks
    /// before overwriting). Documented limit of the debounce window (ADR 0800 amendment); after the commit it is clean.
    /// </summary>
    private static async Task<Scenario> SaveNewerTextThanTheBuffer(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "one ");
        TextDocument v2 = Edit(v1, "two ");
        string path = a.Disk!.Path;
        await File.WriteAllBytesAsync(path, DocumentCodec.Encode(v2).Bytes.ToArray(), Ct);
        TextDocument saved = await TempSessionDir.LoadAsync(path);
        return new Scenario(
            OneWindow(Tab("t", v1, true)),
            OneWindow(Tab("t", saved, false)),
            Map(("t", new ExpectDirty(v1, DiskChange.Changed))),
            Map(("t", new ExpectClean(path))));
    }

    private static async Task<Scenario> CloseDirtyTabWithDiscard(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "other\n");
        TextDocument v1 = Edit(a, "discard me ");
        return new Scenario(
            OneWindow(Tab("t", v1, true), Tab("other", b, false)),
            OneWindow(Tab("other", b, false)),
            Map(("t", new ExpectDirty(v1, DiskChange.Unchanged)), ("other", new ExpectClean(b.Disk!.Path))),
            Map(("t", new ExpectAbsent()), ("other", new ExpectClean(b.Disk!.Path))));
    }

    /// <summary>"Don't save" at exit: the file tab is stored as clean (ADR 0101).</summary>
    private static async Task<Scenario> DontSaveAtExit(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "discard me ");
        return new Scenario(
            OneWindow(Tab("t", v1, true)),
            OneWindow(Tab("t", v1, false)),
            Map(("t", new ExpectDirty(v1, DiskChange.Unchanged))),
            Map(("t", new ExpectClean(a.Disk!.Path))));
    }

    /// <summary>
    /// Save As of a dirty file tab: before the commit the tab comes back as the old file with its unsaved text (the text is
    /// also in the new file: a duplicate, never a loss); after it, the tab is the new file, clean.
    /// </summary>
    private static async Task<Scenario> SaveAs(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "save as ");
        string target = Path.Combine(dir.Docs, "b.md");
        await File.WriteAllBytesAsync(target, DocumentCodec.Encode(v1).Bytes.ToArray(), Ct);
        TextDocument b = await TempSessionDir.LoadAsync(target);
        return new Scenario(
            OneWindow(Tab("t", v1, true)),
            OneWindow(Tab("t", b, false)),
            Map(("t", new ExpectDirty(v1, DiskChange.Unchanged))),
            Map(("t", new ExpectClean(target))));
    }

    private static async Task<Scenario> SaveAsFromUntitled(TempSessionDir dir)
    {
        TextDocument untitled = TextDocument.Create("untitled text\n", DocumentEncoding.Utf8, LineEnding.Lf);
        string target = Path.Combine(dir.Docs, "c.md");
        await File.WriteAllBytesAsync(target, DocumentCodec.Encode(untitled).Bytes.ToArray(), Ct);
        TextDocument c = await TempSessionDir.LoadAsync(target);
        return new Scenario(
            OneWindow(Tab("t", untitled, true) with { UntitledNumber = 1 }),
            OneWindow(Tab("t", c, false)),
            Map(("t", new ExpectDirty(untitled, DiskChange.NotApplicable))),
            Map(("t", new ExpectClean(target))));
    }

    /// <summary>Two dirty tabs edited in one write: both old or both new, never one of each.</summary>
    private static async Task<Scenario> TwoTabsEdited(TempSessionDir dir)
    {
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "b\n");
        TextDocument a1 = Edit(a, "a1 ");
        TextDocument b1 = Edit(b, "b1 ");
        TextDocument a2 = Edit(a1, "a2 ");
        TextDocument b2 = Edit(b1, "b2 ");
        return new Scenario(
            OneWindow(Tab("ta", a1, true), Tab("tb", b1, true)),
            OneWindow(Tab("ta", a2, true), Tab("tb", b2, true)),
            Map(("ta", new ExpectDirty(a1, DiskChange.Unchanged)), ("tb", new ExpectDirty(b1, DiskChange.Unchanged))),
            Map(("ta", new ExpectDirty(a2, DiskChange.Unchanged)), ("tb", new ExpectDirty(b2, DiskChange.Unchanged))));
    }

    public static TheoryData<string, WritePath> Scenarios()
    {
        var data = new TheoryData<string, WritePath>();
        foreach (string name in new[]
        {
            nameof(CleanToDirty), nameof(FurtherEdits), nameof(SaveTheFile), nameof(SaveNewerTextThanTheBuffer),
            nameof(CloseDirtyTabWithDiscard), nameof(DontSaveAtExit), nameof(SaveAs), nameof(SaveAsFromUntitled), nameof(TwoTabsEdited),
        })
        {
            data.Add(name, WritePath.Flush);
            data.Add(name, WritePath.CrashFlush);
        }

        return data;
    }

    private static Task<Scenario> Build(string name, TempSessionDir dir) => name switch
    {
        nameof(CleanToDirty) => CleanToDirty(dir),
        nameof(FurtherEdits) => FurtherEdits(dir),
        nameof(SaveTheFile) => SaveTheFile(dir),
        nameof(SaveNewerTextThanTheBuffer) => SaveNewerTextThanTheBuffer(dir),
        nameof(CloseDirtyTabWithDiscard) => CloseDirtyTabWithDiscard(dir),
        nameof(DontSaveAtExit) => DontSaveAtExit(dir),
        nameof(SaveAs) => SaveAs(dir),
        nameof(SaveAsFromUntitled) => SaveAsFromUntitled(dir),
        nameof(TwoTabsEdited) => TwoTabsEdited(dir),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task A_kill_at_any_step_restores_exactly_the_state_before_or_after_the_change(string scenario, WritePath path)
    {
        var seen = new List<string>();
        for (int k = 0; ; k++)
        {
            using var dir = new TempSessionDir();
            Scenario s = await Build(scenario, dir);
            Dictionary<string, byte[]> userFiles = SnapshotUserFiles(dir);

            int steps = 0;
            bool armed = false;
            SessionWriteStep? killedAt = null;
            string[] visibleAtKill = [];
            string[] finalBefore = [];
            SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
            {
                if (armed && steps++ == k)
                {
                    killedAt = step;
                    visibleAtKill = dir.BufferFiles();
                    throw new SimulatedCrashException();
                }
            }));

            store.Update(s.Before);
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
            finalBefore = [.. dir.BufferFiles().Where(IsFinal)];

            armed = true;
            store.Update(s.After);
            if (path == WritePath.Flush)
            {
                try
                {
                    await store.FlushAsync(Ct);
                }
                catch (SimulatedCrashException)
                {
                }
            }
            else
            {
                CrashFlushResult crash = store.FlushForCrash(Generous);
                Assert.Equal(killedAt is null ? CrashFlushOutcome.Written : CrashFlushOutcome.Failed, crash.Outcome);
            }

            // The process "died" here: the store is abandoned (no Dispose, no further write).
            bool committed = killedAt is null or SessionWriteStep.SessionCommitted or SessionWriteStep.BufferPromoted or SessionWriteStep.BeforeCleanup;
            seen.Add($"k={k} {killedAt?.ToString() ?? "none"} committed={committed}");

            // The CI premise (folio-8gx.12): a new final .fhx file is visible only once the session that references it is on disk.
            if (killedAt is not null && !committed)
            {
                Assert.Empty(visibleAtKill.Where(IsFinal).Except(finalBefore));
            }

            IReadOnlyDictionary<string, Expect> expected = committed ? s.ExpectAfter : s.ExpectBefore;
            SessionRestoreResult restored = await RestoreAndCheckAsync(dir, expected, $"{scenario}/{path}/{seen[^1]}");

            // Restore never writes a user file.
            Assert.Equal(userFiles, SnapshotUserFiles(dir));

            // Next start: the restored state is written (with cleanup) and restored again: nothing recoverable was deleted.
            using (SessionStore next = dir.CreateStore())
            {
                await next.RestoreAsync(Ct);
                next.CompleteRestore();
                next.Update(SnapshotOf(restored));
                SessionFlushResult nextWrite = await next.FlushAsync(Ct);
                Assert.True(nextWrite.Succeeded, string.Join("; ", nextWrite.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
            }

            await RestoreAndCheckAsync(dir, expected, $"{scenario}/{path}/{seen[^1]}/second start");
            Assert.DoesNotContain(dir.BufferFiles(), f => f.EndsWith(".pending", StringComparison.Ordinal) || f.EndsWith(".tmp", StringComparison.Ordinal));

            if (killedAt is null)
            {
                break; // the write completed without reaching step k: every step has been killed once
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(Environment.NewLine, seen));
        Assert.Contains(seen, l => l.Contains("BeforeSessionCommit", StringComparison.Ordinal));
        Assert.Contains(seen, l => l.Contains("SessionCommitted", StringComparison.Ordinal));
        Assert.Contains(seen, l => l.Contains("BeforeCleanup", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("BufferWritten")]
    [InlineData("BeforeSessionCommit")]
    [InlineData("SessionCommitted")]
    [InlineData("BufferPromoted")]
    [InlineData("BeforeCleanup")]
    public async Task A_crash_flush_that_times_out_behind_a_background_write_then_a_kill_restores_a_whole_state(string blockedAtName)
    {
        SessionWriteStep blockedAt = Enum.Parse<SessionWriteStep>(blockedAtName);
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "one ");
        TextDocument v2 = Edit(v1, "two ");
        TextDocument v3 = Edit(v2, "three ");
        using var reached = new ManualResetEventSlim();
        using var die = new ManualResetEventSlim();
        int armed = 0;
        SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (step == blockedAt && Volatile.Read(ref armed) == 1)
            {
                reached.Set();
                die.Wait(TimeSpan.FromSeconds(30));
                throw new SimulatedCrashException(); // the process dies while this write is at this step
            }
        }));
        store.Update(OneWindow(Tab("t", v1, true)));
        Assert.True((await store.FlushAsync(Ct)).Succeeded);

        Volatile.Write(ref armed, 1);
        store.Update(OneWindow(Tab("t", v2, true)));
        Task background = Task.Run(() => store.FlushAsync(Ct), Ct);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(10), Ct));

        // The crash handler runs while the background write holds the gate: it gives up at its deadline.
        store.Update(OneWindow(Tab("t", v3, true)));
        Assert.Equal(CrashFlushOutcome.TimedOut, store.FlushForCrash(TimeSpan.FromMilliseconds(200)).Outcome);
        die.Set();
        await Assert.ThrowsAsync<SimulatedCrashException>(() => background);

        bool committed = blockedAt is SessionWriteStep.SessionCommitted or SessionWriteStep.BufferPromoted or SessionWriteStep.BeforeCleanup;
        await RestoreAndCheckAsync(dir, Map(("t", new ExpectDirty(committed ? v2 : v1, DiskChange.Unchanged))), blockedAt.ToString());
    }

    private static readonly AsyncLocal<bool> InCrashFlush = new();

    [Fact]
    public async Task A_crash_flush_waits_for_the_background_write_then_writes_newer_text_and_each_of_its_kill_points_is_whole()
    {
        for (int k = 0; ; k++)
        {
            using var dir = new TempSessionDir();
            TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
            TextDocument v1 = Edit(a, "one ");
            TextDocument v2 = Edit(v1, "two ");
            using var reached = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            int steps = 0;
            SessionWriteStep? killedAt = null;
            SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
            {
                if (InCrashFlush.Value)
                {
                    // Only the crash flush's own write flows this async-local value.
                    if (steps++ == k)
                    {
                        killedAt = step;
                        throw new SimulatedCrashException();
                    }
                }
                else if (step == SessionWriteStep.BeforeSessionCommit && !reached.IsSet)
                {
                    reached.Set();
                    release.Wait(TimeSpan.FromSeconds(30));
                }
            }));

            store.Update(OneWindow(Tab("t", v1, true)));
            Task<SessionFlushResult> background = Task.Run(() => store.FlushAsync(Ct), Ct);
            Assert.True(reached.Wait(TimeSpan.FromSeconds(10), Ct));

            store.Update(OneWindow(Tab("t", v2, true)));
            Task<CrashFlushResult> crash = Task.Run(() =>
            {
                InCrashFlush.Value = true;
                return store.FlushForCrash(Generous);
            }, Ct);
            await Task.Delay(100, Ct); // the crash flush now waits on the write gate held by the background write
            Assert.False(crash.IsCompleted);
            release.Set();
            Assert.True((await background).Succeeded);

            CrashFlushResult result = await crash;
            bool committed = killedAt is null or SessionWriteStep.SessionCommitted or SessionWriteStep.BufferPromoted or SessionWriteStep.BeforeCleanup;
            Assert.Equal(killedAt is null ? CrashFlushOutcome.Written : CrashFlushOutcome.Failed, result.Outcome);
            await RestoreAndCheckAsync(dir, Map(("t", new ExpectDirty(committed ? v2 : v1, DiskChange.Unchanged))), $"k={k} {killedAt}");

            if (killedAt is null)
            {
                break;
            }
        }
    }

    [Fact]
    public async Task A_buffer_whose_promotion_failed_stays_protected_and_is_restored_from_its_pending_file()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "one ");
        string? held = null;
        FileStream? blocker = null;
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (step == SessionWriteStep.SessionCommitted && blocker is null)
            {
                // Something (an antivirus scan, say) holds the pending file open without delete sharing: the rename fails.
                held = Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles(), f => f.EndsWith(".pending", StringComparison.Ordinal)));
                blocker = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
        }));

        store.Update(OneWindow(Tab("t", v1, true)));
        SessionFlushResult flush = await store.FlushAsync(Ct);
        Assert.True(flush.Succeeded);
        Assert.Contains(flush.Diagnostics, d => d.Code == SessionDiagnosticCode.BufferWriteFailed);
        Assert.True(File.Exists(held));

        using (SessionStore other = dir.CreateStore())
        {
            // Restore reads the pending file (its rename fails too while the file is held).
            SameDocument(v1, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await other.RestoreAsync(Ct)).Outcome).Buffer);
        }

        // A later write keeps it (cleanup must not delete it) and, once the file is free, promotes it.
        store.Update(OneWindow(Tab("t", v1, true) with { ViewMode = "split" }));
        Assert.True((await store.FlushAsync(Ct)).Succeeded);
        Assert.True(File.Exists(held));
        blocker!.Dispose();
        store.Update(OneWindow(Tab("t", v1, true) with { ViewMode = "raw" }));
        Assert.True((await store.FlushAsync(Ct)).Succeeded);
        string final = Assert.Single(dir.BufferFiles());
        Assert.True(IsFinal(final));

        using SessionStore last = dir.CreateStore();
        SameDocument(v1, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await last.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public async Task A_session_from_an_older_build_still_offers_a_newer_orphan_buffer()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "orphan ");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", v1, true)));
            await store.FlushAsync(Ct);
        }

        // Rewrite the session the way an older build left it after a crash between its buffer and session writes: no
        // "bufferCommit" marker and the tab still clean, with the newer buffer on disk.
        string json = await File.ReadAllTextAsync(dir.SessionFile, Ct);
        var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        root.Remove("bufferCommit");
        root["windows"]![0]!["tabs"]![0]!.AsObject()["buffer"] = null;
        await File.WriteAllTextAsync(dir.SessionFile, root.ToJsonString(), Ct);
        string buffer = Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles()));
        File.SetLastWriteTimeUtc(buffer, File.GetLastWriteTimeUtc(dir.SessionFile).AddSeconds(1));

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.IsType<TabRestoreOutcome.Clean>(SingleTab(result).Outcome);
        SameDocument(v1, Assert.Single(result.RecoveredBuffers).Document);
    }

    [Fact]
    public async Task An_unreferenced_buffer_is_never_offered_with_a_current_session_even_when_its_file_time_ties()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(a, "saved ");
        bool crash = false;
        SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (crash && step == SessionWriteStep.BeforeCleanup)
            {
                throw new SimulatedCrashException();
            }
        }));
        store.Update(OneWindow(Tab("t", v1, true)));
        await store.FlushAsync(Ct);

        // The user saves; the clean session is written, then Folio dies before the old buffer is deleted.
        await File.WriteAllBytesAsync(a.Disk!.Path, DocumentCodec.Encode(v1).Bytes.ToArray(), Ct);
        TextDocument saved = await TempSessionDir.LoadAsync(a.Disk.Path);
        crash = true;
        store.Update(OneWindow(Tab("t", saved, false)));
        await Assert.ThrowsAsync<SimulatedCrashException>(() => store.FlushAsync(Ct));

        string leftover = Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles()));
        File.SetLastWriteTimeUtc(leftover, File.GetLastWriteTimeUtc(dir.SessionFile).AddSeconds(1)); // a tie or worse
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.IsType<TabRestoreOutcome.Clean>(SingleTab(result).Outcome);
        Assert.Empty(result.RecoveredBuffers);
    }

    // ---- helpers ----

    private static bool IsFinal(string name) => name.EndsWith(".fhx", StringComparison.Ordinal);

    private static IReadOnlyDictionary<string, Expect> Map(params (string Id, Expect Expect)[] entries) =>
        entries.ToDictionary(e => e.Id, e => e.Expect, StringComparer.Ordinal);

    private static Dictionary<string, byte[]> SnapshotUserFiles(TempSessionDir dir) =>
        Directory.GetFiles(dir.Docs).ToDictionary(f => f, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);

    private static async Task<SessionRestoreResult> RestoreAndCheckAsync(TempSessionDir dir, IReadOnlyDictionary<string, Expect> expected, string context)
    {
        using SessionStore store = dir.CreateStore();
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        Dictionary<string, TabRestoreOutcome> tabs = result.Windows.SelectMany(w => w.Tabs).ToDictionary(t => t.Tab.TabId, t => t.Outcome, StringComparer.Ordinal);
        Assert.True(result.RecoveredBuffers.Count == 0, $"{context}: no buffer may be offered beside a current session");
        foreach ((string id, Expect expect) in expected)
        {
            switch (expect)
            {
                case ExpectAbsent:
                    Assert.False(tabs.ContainsKey(id), $"{context}: tab {id} must not come back");
                    break;
                case ExpectClean clean:
                    Assert.True(tabs.TryGetValue(id, out TabRestoreOutcome? c), $"{context}: tab {id} missing");
                    var cleanOutcome = Assert.IsType<TabRestoreOutcome.Clean>(c);
                    Assert.Equal(clean.Path, cleanOutcome.Path, ignoreCase: true);
                    break;
                case ExpectDirty dirty:
                    Assert.True(tabs.TryGetValue(id, out TabRestoreOutcome? d), $"{context}: tab {id} missing");
                    var dirtyOutcome = d as TabRestoreOutcome.DirtyRestored;
                    Assert.True(dirtyOutcome is not null, $"{context}: tab {id} expected DirtyRestored, was {d!.GetType().Name}");
                    SameDocument(dirty.Document, dirtyOutcome!.Buffer);
                    Assert.Equal(dirty.Change, dirtyOutcome.DiskChange);
                    break;
            }
        }

        Assert.Equal(expected.Count(e => e.Value is not ExpectAbsent), tabs.Count);
        return result;
    }

    /// <summary>What a "next start" would hand the store after recreating the restored tabs.</summary>
    private static SessionSnapshot SnapshotOf(SessionRestoreResult result)
    {
        var tabs = new List<TabSnapshot>();
        foreach (TabRestore tab in result.Windows.SelectMany(w => w.Tabs))
        {
            switch (tab.Outcome)
            {
                case TabRestoreOutcome.DirtyRestored dirty:
                    tabs.Add(new TabSnapshot(tab.Tab.TabId, dirty.Buffer, true) { Path = tab.Tab.Path, UntitledNumber = tab.Tab.UntitledNumber });
                    break;
                case TabRestoreOutcome.Clean clean:
                    tabs.Add(new TabSnapshot(tab.Tab.TabId, TempSessionDir.LoadAsync(clean.Path).GetAwaiter().GetResult(), false) { Path = clean.Path });
                    break;
            }
        }

        return OneWindow([.. tabs]);
    }
}
