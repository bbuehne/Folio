using System.Text;
using Folio.Core.Documents;
using Folio.Core.IO;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>
/// A hot-exit buffer that cannot be loaded at restore is never deleted (folio-yzu.3, ADR 0855): a short block is waited out, anything
/// else is moved to a bounded folder the user is told about.
/// </summary>
public sealed class SessionStoreUnreadBufferTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A session with one unsaved tab; returns its buffer file.</summary>
    private static async Task<(TextDocument Edited, string Buffer)> WriteSessionAsync(TempSessionDir dir)
    {
        TextDocument edited = Edit(await dir.CreateDocumentAsync("a.md", "abc"), "typed ");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", edited, true)));
        await store.FlushAsync(Ct);
        return (edited, Path.Combine(dir.BufferDirectory, Assert.Single(dir.BufferFiles())));
    }

    /// <summary>What the shell does after a restore whose buffer was lost: the tab reopens clean and the next session is written.</summary>
    private static async Task WriteNextSessionAsync(TempSessionDir dir, SessionStore store)
    {
        store.CompleteRestore();
        store.Update(OneWindow(Tab("t", await TempSessionDir.LoadAsync(Path.Combine(dir.Docs, "a.md")), false)));
        await store.FlushAsync(Ct);
    }

    /// <summary>Lets go of <paramref name="held"/> when the store waits for the second time: a moment that depends on the store alone,
    /// not on when a busy thread pool runs a timer (folio-c04).</summary>
    private static SessionStoreOptions FreeOnSecondWait(FileStream held, List<TimeSpan> waits) => TempSessionDir.Options(restoreWaitHook: wait =>
    {
        waits.Add(wait);
        if (waits.Count == 2)
        {
            held.Dispose();
        }
    });

    [Fact]
    public async Task ABufferBlockedForAMoment_IsReadOnceItIsFree()
    {
        using var dir = new TempSessionDir();
        (TextDocument edited, string buffer) = await WriteSessionAsync(dir);
        using var held = new FileStream(buffer, FileMode.Open, FileAccess.Read, FileShare.None);
        List<TimeSpan> waits = [];

        using SessionStore next = dir.CreateStore(FreeOnSecondWait(held, waits));
        SessionRestoreResult result = await next.RestoreAsync(Ct);

        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome).Buffer);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, waits.Count);
    }

    [Fact]
    public async Task ASessionFileBlockedForAMoment_IsReadOnceItIsFree()
    {
        using var dir = new TempSessionDir();
        await WriteSessionAsync(dir);
        using var held = new FileStream(dir.SessionFile, FileMode.Open, FileAccess.Read, FileShare.None);
        List<TimeSpan> waits = [];

        using SessionStore next = dir.CreateStore(FreeOnSecondWait(held, waits));
        SessionRestoreResult result = await next.RestoreAsync(Ct);

        Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(result).Outcome);
        Assert.Equal(2, waits.Count);
    }

    [Fact]
    public async Task ABufferThatCannotBeRead_SurvivesTheNextSessionWrites_AndIsMovedWhenItIsFree()
    {
        using var dir = new TempSessionDir();
        (_, string buffer) = await WriteSessionAsync(dir);
        byte[] bytes = await File.ReadAllBytesAsync(buffer, Ct);
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result;
        await using (HeldFile.AgainstReading(buffer)) // may be renamed, not read
        {
            result = await next.RestoreAsync(Ct);
        }

        var lost = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.NotNull(lost.KeptAt);
        await WriteNextSessionAsync(dir, next);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(lost.KeptAt, Ct));
    }

    [Fact]
    public async Task ABufferThatCanNeitherBeReadNorMoved_StaysWhereItIs_AlsoForALaterStore()
    {
        using var dir = new TempSessionDir();
        (_, string buffer) = await WriteSessionAsync(dir);
        byte[] bytes = await File.ReadAllBytesAsync(buffer, Ct);
        Directory.CreateDirectory(dir.Paths.UnreadableBuffersDirectory); // it lies in the folder that is closed elsewhere than on Windows
        await using (HeldFile.Completely(buffer))
        {
            using SessionStore next = dir.CreateStore();
            var lost = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(await next.RestoreAsync(Ct)).Outcome);
            Assert.Equal(buffer, lost.KeptAt);
            await WriteNextSessionAsync(dir, next);
        }

        // Free now, and unknown to a store that never restored (SessionStorePersistence.Resume): moved, not deleted.
        using (SessionStore later = dir.CreateStore())
        {
            later.Update(OneWindow());
            await later.FlushAsync(Ct);
        }

        Assert.Equal(bytes, await File.ReadAllBytesAsync(Assert.Single(Directory.GetFiles(dir.Paths.UnreadableBuffersDirectory, "*.fhx")), Ct));
    }

    [Fact]
    public async Task ADamagedBuffer_IsKept_AndItsPlaceIsNamed()
    {
        using var dir = new TempSessionDir();
        (_, string buffer) = await WriteSessionAsync(dir);
        byte[] bytes = await File.ReadAllBytesAsync(buffer, Ct);
        bytes[^1] ^= 0xFF;
        await File.WriteAllBytesAsync(buffer, bytes, Ct);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        await WriteNextSessionAsync(dir, next);

        var lost = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.StartsWith(dir.Paths.UnreadableBuffersDirectory, lost.KeptAt, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(lost.KeptAt!, Ct));
    }

    [Fact]
    public async Task ABufferOfANewerFormat_IsKept_AndSaysSo()
    {
        using var dir = new TempSessionDir();
        (_, string buffer) = await WriteSessionAsync(dir);

        // The same buffer as a newer Folio would write it, correctly named and referenced.
        byte[] bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(await File.ReadAllBytesAsync(buffer, Ct))
            .Replace("\"formatVersion\":1", "\"formatVersion\":9", StringComparison.Ordinal));
        string sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        await File.WriteAllBytesAsync(Path.Combine(dir.BufferDirectory, sha + ".fhx"), bytes, Ct);
        string json = (await File.ReadAllTextAsync(dir.SessionFile, Ct)).Replace(Path.GetFileNameWithoutExtension(buffer), sha, StringComparison.Ordinal);
        await File.WriteAllTextAsync(dir.SessionFile, json, Ct);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        await WriteNextSessionAsync(dir, next);

        var lost = Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(result).Outcome);
        Assert.Contains("newer version of Folio", lost.Reason, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(lost.KeptAt!, Ct));
    }

    [Fact]
    public async Task AFolioThatDiedAfterKeepingABuffer_StillFindsIt()
    {
        using var dir = new TempSessionDir();
        (TextDocument edited, string buffer) = await WriteSessionAsync(dir);
        using (SessionStore first = dir.CreateStore())
        {
            await using (HeldFile.AgainstReading(buffer))
            {
                Assert.IsType<TabRestoreOutcome.BufferUnavailable>(SingleTab(await first.RestoreAsync(Ct)).Outcome);
            }
        }

        // No session was written since: the old one still references the buffer, which now lies in the kept folder.
        using SessionStore next = dir.CreateStore();
        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public void KeptBuffers_AreBoundedByAgeCountAndSize_ButTheNewestStays()
    {
        using var dir = new TempSessionDir();
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var kept = new UnreadableBufferStore(Path.Combine(dir.Root, "kept"), clock) { MaxFiles = 2, MaxTotalBytes = 100, MaxAge = TimeSpan.FromDays(30) };
        string Keep(char c, int size)
        {
            string path = Path.Combine(dir.Root, new string(c, 64) + ".fhx");
            File.WriteAllBytes(path, new byte[size]);
            File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)); // an old buffer is not an old copy
            clock.Now += TimeSpan.FromHours(1);
            return kept.Keep(path);
        }

        string a = Keep('a', 10), b = Keep('b', 10), c = Keep('c', 10);
        Assert.False(File.Exists(a)); // count
        Assert.True(File.Exists(b) && File.Exists(c));
        string d = Keep('d', 500);
        Assert.True(File.Exists(d)); // larger than the whole limit, but the newest
        Assert.False(File.Exists(b) || File.Exists(c)); // size
        clock.Now += TimeSpan.FromDays(31);
        string e = Keep('e', 1);
        Assert.False(File.Exists(d)); // age
        Assert.True(File.Exists(e));
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
