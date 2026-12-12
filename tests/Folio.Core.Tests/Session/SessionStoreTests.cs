using System.Diagnostics;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

public sealed class SessionStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- round trips and outcomes ----

    [Fact]
    public async Task NoSessionFile_RestoresNothing_WithoutDiagnostics()
    {
        using var dir = new TempSessionDir();
        using SessionStore store = dir.CreateStore();

        SessionRestoreResult result = await store.RestoreAsync(Ct);

        Assert.Null(result.Session);
        Assert.Empty(result.Windows);
        Assert.Empty(result.RecoveredBuffers);
        Assert.Empty(result.Diagnostics);
        Assert.False(File.Exists(dir.SessionFile));
    }

    [Fact]
    public async Task WindowsTabsViewStateAndPlacement_RoundTrip()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "# B\n");
        TextDocument c = await dir.CreateDocumentAsync("c.md", "# C\n");
        var view = new TabViewState
        {
            CaretLine = 3,
            CaretColumn = 7,
            FirstVisibleLine = 2,
            Blobs = new Dictionary<string, string> { ["monaco"] = "{\"cursorState\":[1,2]}", ["preview"] = "0.25" },
        };
        var placement2 = new WindowPlacement(new PlacementRect(-1500, 40, 1024, 700), true, new PlacementRect(-1920, 0, 1920, 1080));
        var snapshot = new SessionSnapshot(
            [
                new WindowSnapshot(Placement, [Tab("t1", a, false) with { ViewMode = "split", ViewState = view }, Tab("t2", b, false)], 1),
                new WindowSnapshot(placement2, [Tab("t3", c, false) with { ViewMode = "rendered" }], 0),
            ],
            ActiveWindowIndex: 1);

        using (SessionStore store = dir.CreateStore())
        {
            store.Update(snapshot);
            SessionFlushResult flush = await store.FlushAsync(Ct);
            Assert.True(flush.Written);
            Assert.True(flush.Succeeded);
            Assert.Empty(flush.UnprotectedTabIds);
        }

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(1, result.ActiveWindowIndex);
        Assert.Equal(2, result.Windows.Count);
        WindowRestore w1 = result.Windows[0];
        Assert.Equal(Placement, w1.Placement);
        Assert.Equal(1, w1.ActiveTabIndex);
        Assert.Equal(["t1", "t2"], w1.Tabs.Select(t => t.Tab.TabId));
        SessionTab t1 = w1.Tabs[0].Tab;
        Assert.Equal("split", t1.ViewMode);
        Assert.Equal(3, t1.ViewState.CaretLine);
        Assert.Equal(7, t1.ViewState.CaretColumn);
        Assert.Equal(2, t1.ViewState.FirstVisibleLine);
        Assert.Equal(view.Blobs.OrderBy(p => p.Key), t1.ViewState.Blobs.OrderBy(p => p.Key));
        Assert.Equal(a.Disk, t1.Disk);
        Assert.Equal(new TabRestoreOutcome.Clean(a.Disk!.Path), w1.Tabs[0].Outcome);
        Assert.Equal(placement2, result.Windows[1].Placement);
        Assert.Equal("rendered", result.Windows[1].Tabs[0].Tab.ViewMode);
        Assert.Empty(dir.BufferFiles());
    }

    [Fact]
    public async Task CleanTabWhoseFileIsGone_IsMissing()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "x");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", a, false)));
            await store.FlushAsync(Ct);
        }

        File.Delete(a.Disk!.Path);
        using SessionStore next = dir.CreateStore();
        TabRestore tab = SingleTab(await next.RestoreAsync(Ct));
        Assert.Equal(new TabRestoreOutcome.Missing(a.Disk.Path), tab.Outcome);
    }

    [Fact]
    public async Task DirtyFileTab_RestoresExactBuffer_AndReportsDiskUnchanged()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "line1\r\nline2\nline3");
        TextDocument edited = Edit(original, "new\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", edited, true)));
            SessionFlushResult flush = await store.FlushAsync(Ct);
            Assert.Equal(1, flush.BuffersWritten);
            Assert.Empty(flush.UnprotectedTabIds);
        }

        Assert.Single(dir.BufferFiles());
        using SessionStore next = dir.CreateStore();
        TabRestore tab = SingleTab(await next.RestoreAsync(Ct));
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tab.Outcome);
        SameDocument(edited, dirty.Buffer);
        Assert.Equal(original.Disk, dirty.OriginalDisk);
        Assert.Equal(DiskChange.Unchanged, dirty.DiskChange);
    }

    [Theory]
    [InlineData("same length", DiskChange.Changed)]
    [InlineData("longer content here", DiskChange.Changed)]
    [InlineData(null, DiskChange.Missing)]
    public async Task DirtyFileTab_DetectsFileChangedWhileClosed(string? newContent, DiskChange expected)
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "orig length");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", Edit(original, "x"), true)));
            await store.FlushAsync(Ct);
        }

        if (newContent is null)
        {
            File.Delete(original.Disk!.Path);
        }
        else
        {
            await File.WriteAllTextAsync(original.Disk!.Path, newContent, Ct);
        }

        using SessionStore next = dir.CreateStore();
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome);
        Assert.Equal(expected, dirty.DiskChange);
        Assert.Equal("xorig length", dirty.Buffer.Text);
    }

    [Fact]
    public async Task UntitledTabs_DirtyAreKept_EmptyAreDropped()
    {
        using var dir = new TempSessionDir();
        TextDocument empty = TextDocument.Create(string.Empty, DocumentEncoding.Utf8, LineEnding.Lf);
        TextDocument text = TextDocument.Create("notes\r\nmore", DocumentEncoding.Utf8, LineEnding.CrLf);
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(
                new TabSnapshot("u1", empty, false) { UntitledNumber = 1 },
                new TabSnapshot("u2", text, true) { UntitledNumber = 2 }));
            await store.FlushAsync(Ct);
        }

        using SessionStore next = dir.CreateStore();
        TabRestore tab = SingleTab(await next.RestoreAsync(Ct));
        Assert.Equal("u2", tab.Tab.TabId);
        Assert.Null(tab.Tab.Path);
        Assert.Equal(2, tab.Tab.UntitledNumber);
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(tab.Outcome);
        SameDocument(text, dirty.Buffer);
        Assert.Equal(DiskChange.NotApplicable, dirty.DiskChange);
    }

    [Fact]
    public async Task ActiveTab_FollowsDroppedTabs()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument empty = TextDocument.Create(string.Empty, DocumentEncoding.Utf8, LineEnding.Lf);
        TextDocument c = await dir.CreateDocumentAsync("c.md", "c");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(new SessionSnapshot([new WindowSnapshot(null, [Tab("a", a, false), new TabSnapshot("e", empty, false), Tab("c", c, false)], 2)]));
            await store.FlushAsync(Ct);
        }

        using SessionStore next = dir.CreateStore();
        WindowRestore window = Assert.Single((await next.RestoreAsync(Ct)).Windows);
        Assert.Null(window.Placement);
        Assert.Equal(["a", "c"], window.Tabs.Select(t => t.Tab.TabId));
        Assert.Equal(1, window.ActiveTabIndex);
    }

    // ---- tolerant load ----

    [Theory]
    [InlineData("")]
    [InlineData("{ \"schemaVersion\": 1, \"windows\": [ { \"tabs\": [")]
    [InlineData("[1,2,3]")]
    [InlineData("\u0000\u0001garbage")]
    public async Task CorruptOrTornSessionFile_RestoresNothing_WithDiagnostic(string content)
    {
        using var dir = new TempSessionDir();
        Directory.CreateDirectory(Path.GetDirectoryName(dir.SessionFile)!);
        await File.WriteAllTextAsync(dir.SessionFile, content, Ct);
        using SessionStore store = dir.CreateStore();

        SessionRestoreResult result = await store.RestoreAsync(Ct);

        Assert.Null(result.Session);
        Assert.Empty(result.Windows);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.CorruptSessionFile);
    }

    [Fact]
    public async Task SessionPathIsAFolder_IsUnreadable_NotAnException()
    {
        using var dir = new TempSessionDir();
        Directory.CreateDirectory(dir.SessionFile);
        using SessionStore store = dir.CreateStore();

        SessionRestoreResult result = await store.RestoreAsync(Ct);

        Assert.Empty(result.Windows);
    }

    [Fact]
    public async Task NewerSchemaWithUnknownFields_IsReadBestEffort_AndBadEntriesSkipped()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        string json = $$"""
            {
              "schemaVersion": 99,
              "futureField": { "x": [1, 2] },
              "activeWindow": 5,
              "windows": [
                {
                  "placement": { "bounds": { "left": 1, "top": 2, "width": "wide", "height": 4 } },
                  "activeTab": 9,
                  "newWindowThing": true,
                  "tabs": [
                    { "id": "bad-no-path" },
                    { "id": "rel", "path": "relative\\file.md" },
                    "not an object",
                    { "id": "good", "path": {{System.Text.Json.JsonSerializer.Serialize(a.Disk!.Path)}}, "viewMode": "split", "extra": 1,
                      "viewState": { "caretLine": -4, "blobs": { "m": "ok", "n": 5 } } }
                  ]
                },
                42
              ]
            }
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(dir.SessionFile)!);
        await File.WriteAllTextAsync(dir.SessionFile, json, Ct);
        using SessionStore store = dir.CreateStore();

        SessionRestoreResult result = await store.RestoreAsync(Ct);

        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.NewerSchema);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.InvalidEntry);
        Assert.Equal(0, result.ActiveWindowIndex);
        WindowRestore window = Assert.Single(result.Windows);
        Assert.Null(window.Placement);
        TabRestore tab = Assert.Single(window.Tabs);
        Assert.Equal("good", tab.Tab.TabId);
        Assert.Equal("split", tab.Tab.ViewMode);
        Assert.Null(tab.Tab.ViewState.CaretLine);
        Assert.Equal("ok", Assert.Single(tab.Tab.ViewState.Blobs).Value);
        Assert.Equal(0, window.ActiveTabIndex);
    }

    [Fact]
    public async Task CorruptBuffer_FallsBackWithDiagnostic()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "abc");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", Edit(a, "x"), true)));
            await store.FlushAsync(Ct);
        }

        string buffer = Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles()));
        byte[] bytes = await File.ReadAllBytesAsync(buffer, Ct);
        bytes[^1] ^= 0xFF;
        await File.WriteAllBytesAsync(buffer, bytes, Ct);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        var unavailable = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.Equal(a.Disk!.Path, unavailable.Path);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.BufferCorrupt && d.TabId == "t");
    }

    [Fact]
    public async Task MissingBuffer_FallsBackWithDiagnostic()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "abc");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", Edit(a, "x"), true)));
            await store.FlushAsync(Ct);
        }

        File.Delete(Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles())));

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.BufferMissing);
    }

    [Fact]
    public async Task BufferReferenceWithPathTraversal_IsRejected()
    {
        using var dir = new TempSessionDir();
        string json = """
            { "schemaVersion": 1, "windows": [ { "tabs": [
              { "id": "t", "buffer": { "file": "..\\..\\roaming\\settings.json", "sha256": "x", "length": 1 } } ] } ] }
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(dir.SessionFile)!);
        await File.WriteAllTextAsync(dir.SessionFile, json, Ct);
        using SessionStore store = dir.CreateStore();

        SessionRestoreResult result = await store.RestoreAsync(Ct);

        var outcome = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.Null(outcome.Path);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.BufferCorrupt);
    }

    // ---- crash safety: ordering and failure injection ----

    [Fact]
    public async Task CrashAfterBuffersBeforeSession_LeavesSessionFileByteIdentical()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(original, "one ");

        (byte[] sessionBefore, string v1Buffer) = await WriteThenCrashAsync(dir, v1, Edit(v1, "two "), SessionWriteStep.BeforeSessionCommit);

        // The new buffer is on disk, but the session and the buffer it references are untouched.
        Assert.Equal(sessionBefore, await File.ReadAllBytesAsync(dir.SessionFile, Ct));
        Assert.Contains(v1Buffer, dir.BufferFiles());
        Assert.Equal(2, dir.BufferFiles().Length);
    }

    [Fact]
    public async Task CrashBeforeSessionCommit_RestoreSeesPreviousState()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(original, "one ");
        TextDocument v2 = Edit(v1, "two ");
        await WriteThenCrashAsync(dir, v1, v2, SessionWriteStep.BeforeSessionCommit);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);

        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome);
        SameDocument(v1, dirty.Buffer);

        // v2 never got past its pending name (folio-8gx.12): no committed session describes it, so it is not offered
        // (the session is the single source of truth; before the amendment it was offered by a file-time comparison).
        Assert.Empty(result.RecoveredBuffers);
        Assert.Single(dir.BufferFiles(), f => f.EndsWith(".fhx", StringComparison.Ordinal));
        Assert.Single(dir.BufferFiles(), f => f.EndsWith(".pending", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CrashOnFirstBufferWrite_RestoreSeesPreviousState()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(original, "one ");
        TextDocument v2 = Edit(v1, "two ");
        await WriteThenCrashAsync(dir, v1, v2, SessionWriteStep.BufferWritten);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        SameDocument(v1, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome).Buffer);
    }

    [Fact]
    public async Task CrashBeforeCleanup_RestoreSeesNewState_AndOldBufferIsCleanedLater()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(original, "one ");
        TextDocument v2 = Edit(v1, "two ");
        (_, string v1Buffer) = await WriteThenCrashAsync(dir, v1, v2, SessionWriteStep.BeforeCleanup);
        Assert.Equal(2, dir.BufferFiles().Length);

        // In real use two writes are at least a debounce apart; here they ran within the same file-system timestamp
        // tick, where a tie is deliberately offered as recoverable. Age the leftover to the realistic case.
        File.SetLastWriteTimeUtc(Path.Combine(dir.BufferDirectory, v1Buffer), File.GetLastWriteTimeUtc(dir.SessionFile).AddMinutes(-1));

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        var dirty = Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome);
        SameDocument(v2, dirty.Buffer);
        Assert.Empty(result.RecoveredBuffers); // the leftover is older than the session

        next.CompleteRestore();
        next.Update(OneWindow(Tab("t", dirty.Buffer, true)));
        SessionFlushResult flush = await next.FlushAsync(Ct);
        Assert.Equal(1, flush.OrphansDeleted);
        Assert.Single(dir.BufferFiles());
    }

    /// <summary>Writes v1 successfully, then crashes at <paramref name="crashAt"/> while writing v2. Returns the v1 session bytes and buffer name.</summary>
    private static async Task<(byte[] Session, string Buffer)> WriteThenCrashAsync(TempSessionDir dir, TextDocument v1, TextDocument v2, SessionWriteStep crashAt)
    {
        bool crash = false;
        var store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (crash && step == crashAt)
            {
                throw new SimulatedCrashException();
            }
        }));
        store.Update(OneWindow(Tab("t", v1, true)));
        Assert.True((await store.FlushAsync(Ct)).Succeeded);
        byte[] session = await File.ReadAllBytesAsync(dir.SessionFile, Ct);
        string buffer = Assert.Single(dir.BufferFiles());

        crash = true;
        store.Update(OneWindow(Tab("t", v2, true)));
        await Assert.ThrowsAsync<SimulatedCrashException>(() => store.FlushAsync(Ct));

        // The process "died": the store is abandoned without Dispose, so nothing else is written.
        return (session, buffer);
    }

    [Fact]
    public async Task SessionWriteFails_PreviousSessionAndItsBuffersSurvive()
    {
        using var dir = new TempSessionDir();
        TextDocument original = await dir.CreateDocumentAsync("a.md", "base\n");
        TextDocument v1 = Edit(original, "one ");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", v1, true)));
        await store.FlushAsync(Ct);
        string v1Buffer = Assert.Single(dir.BufferFiles());

        SessionFlushResult failed;
        using (new FileStream(dir.SessionFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.Update(OneWindow(Tab("t", Edit(v1, "two "), true)));
            failed = await store.FlushAsync(Ct);
        }

        Assert.False(failed.Succeeded);
        Assert.False(failed.Written);
        Assert.Contains(failed.Diagnostics, d => d.Code == SessionDiagnosticCode.SessionWriteFailed);
        Assert.Contains(v1Buffer, dir.BufferFiles());
        Assert.Equal(0, failed.OrphansDeleted);

        using SessionStore other = dir.CreateStore();
        SameDocument(v1, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await other.RestoreAsync(Ct)).Outcome).Buffer);

        // The pending snapshot was not marked written, so the next flush retries it.
        SessionFlushResult retry = await store.FlushAsync(Ct);
        Assert.True(retry.Written);
    }

    // ---- orphan cleanup and restore protection ----

    [Fact]
    public async Task SavedOrClosedTab_ItsBufferIsDeletedAfterTheNextWrite()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "b");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("a", Edit(a, "1"), true), Tab("b", Edit(b, "2"), true)));
        await store.FlushAsync(Ct);
        Assert.Equal(2, dir.BufferFiles().Length);

        store.Update(OneWindow(Tab("a", a, false)));
        SessionFlushResult flush = await store.FlushAsync(Ct);

        Assert.Equal(2, flush.OrphansDeleted);
        Assert.Empty(dir.BufferFiles());
    }

    [Fact]
    public async Task UnchangedBuffer_IsNotRewritten()
    {
        using var dir = new TempSessionDir();
        TextDocument edited = Edit(await dir.CreateDocumentAsync("a.md", "a"), "1");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", edited, true)));
        Assert.Equal(1, (await store.FlushAsync(Ct)).BuffersWritten);
        DateTime firstWrite = File.GetLastWriteTimeUtc(Path.Combine(dir.BufferDirectory, dir.BufferFiles()[0]));

        store.Update(OneWindow(Tab("t", edited, true) with { ViewMode = "split" }));
        SessionFlushResult second = await store.FlushAsync(Ct);

        Assert.Equal(0, second.BuffersWritten);
        Assert.Equal(1, second.BuffersReused);
        Assert.Equal(firstWrite, File.GetLastWriteTimeUtc(Path.Combine(dir.BufferDirectory, dir.BufferFiles()[0])));
    }

    [Fact]
    public async Task BuffersFromThePreviousSession_AreProtectedUntilCompleteRestore()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", Edit(a, "1"), true)));
            await store.FlushAsync(Ct);
        }

        using SessionStore next = dir.CreateStore();
        await next.RestoreAsync(Ct);

        // The shell writes before it has recreated the restored tab: nothing may be lost.
        next.Update(SessionSnapshot.Empty);
        Assert.Equal(0, (await next.FlushAsync(Ct)).OrphansDeleted);
        Assert.Single(dir.BufferFiles());

        next.CompleteRestore();
        next.Update(new SessionSnapshot([]) { ActiveWindowIndex = 0 });
        Assert.Equal(1, (await next.FlushAsync(Ct)).OrphansDeleted);
        Assert.Empty(dir.BufferFiles());
    }

    [Fact]
    public async Task StrayTempFilesAndForeignFiles_CleanupRemovesOnlyOurLeftovers()
    {
        using var dir = new TempSessionDir();
        Directory.CreateDirectory(dir.BufferDirectory);
        string stem = new('a', 64);
        await File.WriteAllTextAsync(Path.Combine(dir.BufferDirectory, stem + ".fhx." + Guid.NewGuid().ToString("N") + ".tmp"), "partial", Ct);
        await File.WriteAllTextAsync(Path.Combine(dir.BufferDirectory, "readme.txt"), "not ours", Ct);
        using SessionStore store = dir.CreateStore();
        store.CompleteRestore();

        store.Update(SessionSnapshot.Empty);
        SessionFlushResult flush = await store.FlushAsync(Ct);

        Assert.Equal(1, flush.OrphansDeleted);
        Assert.Equal(["readme.txt"], dir.BufferFiles());
    }

    [Fact]
    public async Task UnusableSession_OffersEveryValidBuffer()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument edited = Edit(a, "unsaved ");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", edited, true)));
            await store.FlushAsync(Ct);
        }

        await File.WriteAllTextAsync(dir.SessionFile, "{ torn", Ct);
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);

        Assert.Empty(result.Windows);
        RecoveredBuffer recovered = Assert.Single(result.RecoveredBuffers);
        SameDocument(edited, recovered.Document);
    }

    // ---- hot exit setting ----

    [Fact]
    public async Task HotExitOff_WritesNoBuffers_KeepsFileTabs_ReportsUnprotected()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument untitled = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);
        using (SessionStore store = dir.CreateStore(TempSessionDir.Options(hotExit: false)))
        {
            store.Update(OneWindow(Tab("a", Edit(a, "x"), true), new TabSnapshot("u", untitled, true) { UntitledNumber = 1 }));
            SessionFlushResult flush = await store.FlushAsync(Ct);
            Assert.Equal(["a", "u"], flush.UnprotectedTabIds.Order());
            Assert.Equal(0, flush.BuffersWritten);
        }

        Assert.Empty(dir.BufferFiles());
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.False(result.Session!.HotExitEnabled);
        Assert.Equal(new TabRestoreOutcome.Clean(a.Disk!.Path), SingleTab(result).Outcome);
    }

    [Fact]
    public async Task DisablingHotExit_KeepsExistingBuffersUntilCleanExit()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument v1 = Edit(a, "1");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", v1, true)));
        await store.FlushAsync(Ct);
        string buffer = Assert.Single(dir.BufferFiles());

        store.HotExitEnabled = false;
        store.Update(OneWindow(Tab("t", Edit(v1, "2"), true)));
        SessionFlushResult whileOff = await store.FlushAsync(Ct);

        Assert.Equal(["t"], whileOff.UnprotectedTabIds);
        Assert.Equal([buffer], dir.BufferFiles());
        using (SessionStore probe = dir.CreateStore())
        {
            // A crash now would still bring back the last protected text.
            SameDocument(v1, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await probe.RestoreAsync(Ct)).Outcome).Buffer);
        }

        // Clean exit (the shell resolved the dirty tab with the user): nothing is kept.
        SessionFlushResult exit = await store.ExitAsync(OneWindow(Tab("t", a, false)), Ct);
        Assert.True(exit.Succeeded);
        Assert.Empty(dir.BufferFiles());
        using SessionStore after = dir.CreateStore();
        Assert.Equal(new TabRestoreOutcome.Clean(a.Disk!.Path), SingleTab(await after.RestoreAsync(Ct)).Outcome);
    }

    [Fact]
    public async Task ExitWithHotExitOn_KeepsDirtyBuffers_AndIgnoresLaterUpdates()
    {
        using var dir = new TempSessionDir();
        TextDocument v1 = Edit(await dir.CreateDocumentAsync("a.md", "a"), "1");
        using SessionStore store = dir.CreateStore();

        SessionFlushResult exit = await store.ExitAsync(OneWindow(Tab("t", v1, true)), Ct);
        store.Update(SessionSnapshot.Empty);
        SessionFlushResult after = await store.FlushAsync(Ct);

        Assert.True(exit.Written);
        Assert.Empty(exit.UnprotectedTabIds);
        Assert.False(after.Written);
        Assert.Single(dir.BufferFiles());
    }

    // ---- limits ----

    [Fact]
    public async Task BufferOverTheSizeLimit_IsUnprotected()
    {
        using var dir = new TempSessionDir();
        TextDocument big = TextDocument.Create(new string('x', 5000), DocumentEncoding.Utf8, LineEnding.Lf);
        TextDocument small = TextDocument.Create("small", DocumentEncoding.Utf8, LineEnding.Lf);
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(maxBuffer: 2000));
        store.Update(OneWindow(new TabSnapshot("big", big, true), new TabSnapshot("small", small, true)));

        SessionFlushResult flush = await store.FlushAsync(Ct);

        Assert.Equal(["big"], flush.UnprotectedTabIds);
        Assert.Contains(flush.Diagnostics, d => d.Code == SessionDiagnosticCode.BufferTooLarge && d.TabId == "big");
        Assert.Single(dir.BufferFiles());
    }

    [Fact]
    public async Task BuffersOverTheTotalLimit_LaterOnesAreUnprotected()
    {
        using var dir = new TempSessionDir();
        TextDocument one = TextDocument.Create(new string('1', 800), DocumentEncoding.Utf8, LineEnding.Lf);
        TextDocument two = TextDocument.Create(new string('2', 800), DocumentEncoding.Utf8, LineEnding.Lf);
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(maxTotal: 1500));
        store.Update(OneWindow(new TabSnapshot("one", one, true), new TabSnapshot("two", two, true)));

        SessionFlushResult flush = await store.FlushAsync(Ct);

        Assert.Equal(["two"], flush.UnprotectedTabIds);
        Assert.Contains(flush.Diagnostics, d => d.Code == SessionDiagnosticCode.TotalBufferLimit);
    }

    [Fact]
    public async Task OversizedViewState_IsDropped_WithDiagnostic()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        var view = new TabViewState { Blobs = new Dictionary<string, string> { ["big"] = new('v', SessionStoreOptions.DefaultMaxViewStateBlobChars + 1), ["ok"] = "1" } };
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", a, false) with { ViewState = view }));

        SessionFlushResult flush = await store.FlushAsync(Ct);

        Assert.Contains(flush.Diagnostics, d => d.Code == SessionDiagnosticCode.ViewStateDropped);
        using SessionStore next = dir.CreateStore();
        Assert.Equal(["ok"], SingleTab(await next.RestoreAsync(Ct)).Tab.ViewState.Blobs.Keys);
    }

    [Fact]
    public void Update_RejectsTabsWithoutId()
    {
        using var dir = new TempSessionDir();
        using SessionStore store = dir.CreateStore();
        TextDocument doc = TextDocument.Create("x", DocumentEncoding.Utf8, LineEnding.Lf);
        Assert.Throws<ArgumentException>(() => store.Update(OneWindow(new TabSnapshot(string.Empty, doc, true))));
    }

    // ---- threading ----

    [Fact]
    public async Task UpdateDuringFlush_DoesNotBlock_AndIsWrittenByTheNextFlush()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using var reached = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int blocked = 0;
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (step == SessionWriteStep.BeforeSessionCommit && Interlocked.Exchange(ref blocked, 1) == 0)
            {
                reached.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            }
        }));

        store.Update(OneWindow(Tab("first", a, false)));
        Task<SessionFlushResult> flushing = store.FlushAsync(Ct);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(10), Ct), "the flush never reached the commit step");

        var watch = Stopwatch.StartNew();
        store.Update(OneWindow(Tab("second", Edit(a, "x"), true)));
        store.HotExitEnabled = true;
        watch.Stop();
        Assert.False(flushing.IsCompleted);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Update blocked for {watch.Elapsed}");

        release.Set();
        Assert.True((await flushing).Written);
        Assert.True((await store.FlushAsync(Ct)).Written);

        using SessionStore next = dir.CreateStore();
        Assert.Equal("second", SingleTab(await next.RestoreAsync(Ct)).Tab.TabId);
    }

    [Fact]
    public async Task Update_IsWrittenInTheBackgroundAfterTheDebounce()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        var written = new TaskCompletionSource<SessionFlushResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        using SessionStore store = dir.CreateStore(new SessionStoreOptions { Debounce = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromSeconds(1) });
        store.WriteCompleted += (_, result) => written.TrySetResult(result);

        store.Update(OneWindow(Tab("t", Edit(a, "x"), true)));
        SessionFlushResult result = await written.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(result.Written);
        Assert.True(File.Exists(dir.SessionFile));
        Assert.Single(dir.BufferFiles());
    }

    [Fact]
    public async Task Dispose_FlushesPendingUpdate()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", a, false)));
        }

        using SessionStore next = dir.CreateStore();
        Assert.Equal("t", SingleTab(await next.RestoreAsync(Ct)).Tab.TabId);
    }

    // ---- large buffers ----

    [Fact]
    public async Task TwentyMegabyteBuffer_RoundTrips_TimingReported()
    {
        using var dir = new TempSessionDir();
        var builder = new StringBuilder(20 * 1024 * 1024 + 100);
        int line = 0;
        while (builder.Length < 20 * 1024 * 1024)
        {
            builder.Append("Line ").Append(line).Append(" of a large Markdown document, with ü and €.").Append(line % 3 == 0 ? "\r\n" : "\n");
            line++;
        }

        string path = Path.Combine(dir.Docs, "large.md");
        await File.WriteAllTextAsync(path, builder.ToString(), new UTF8Encoding(false), Ct);
        TextDocument original = await TempSessionDir.LoadAsync(path);
        TextDocument edited = Edit(original, "edited\n");
        using SessionStore store = dir.CreateStore();

        store.Update(OneWindow(Tab("t", edited, true)));
        var watch = Stopwatch.StartNew();
        SessionFlushResult first = await store.FlushAsync(Ct);
        TimeSpan firstFlush = watch.Elapsed;

        store.Update(OneWindow(Tab("t", edited, true) with { ViewMode = "split" }));
        watch.Restart();
        SessionFlushResult second = await store.FlushAsync(Ct);
        TimeSpan unchangedFlush = watch.Elapsed;

        using SessionStore next = dir.CreateStore();
        watch.Restart();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        TimeSpan restore = watch.Elapsed;

        Assert.Equal(1, first.BuffersWritten);
        Assert.Equal(1, second.BuffersReused);
        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome).Buffer);
        long bufferBytes = new FileInfo(Path.Combine(dir.BufferDirectory, dir.BufferFiles()[0])).Length;
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"20 MB hot exit: {edited.Text.Length:N0} chars, buffer file {bufferBytes:N0} bytes; first flush {firstFlush.TotalMilliseconds:F0} ms, " +
            $"unchanged flush {unchangedFlush.TotalMilliseconds:F0} ms, restore (read, hash, decode, disk probe) {restore.TotalMilliseconds:F0} ms");
    }
}
