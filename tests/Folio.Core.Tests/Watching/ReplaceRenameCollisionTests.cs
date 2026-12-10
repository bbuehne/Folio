using System.Diagnostics;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// Measures how often Folio's reads of a watched file make another program's replace-rename (the usual atomic save:
/// write a temp file, then <c>File.Move(temp, target, overwrite: true)</c>) fail on Windows (folio-53e, ADR 0375).
/// </summary>
/// <remarks>
/// <para>
/// On NTFS a rename that replaces a file fails with "access denied" while any process has the target open, whatever the
/// sharing mode; only a renamer using POSIX rename semantics avoids it, and .NET, Node and Python do not. Folio cannot make its
/// reads collision-free; it can make them short and rare. These tests run a real <see cref="FileChangeMonitor"/> against a
/// temp file and an "agent" that saves by temp + replace-rename without retrying, and count the saves whose rename was refused
/// at the first attempt. The numbers go to the test output (they are recorded in ADR 0375); the tests assert only what is
/// stable: that the monitor lands on the final content, and that a loose upper bound on the blocked fraction holds.
/// </para>
/// <para>
/// The "hold" measurements run one Folio operation in a tight loop against a rename loop at random moments. The fraction of
/// renames refused at their first attempt is then about the fraction of time Folio has the file open, so times the operation's
/// period it estimates how long one operation holds the file. They report only (the times depend on the machine and on
/// antivirus scanning at open).
/// </para>
/// </remarks>
public sealed class ReplaceRenameCollisionTests
{
    private const int SmallBytes = 1024;
    private const int LargeBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        TestContext.Current.SendDiagnosticMessage(line);
    }

    [Theory]
    [InlineData(SmallBytes, 1500)]
    [InlineData(LargeBytes, 40)]
    public async Task AgentSavingInATightLoop_AgainstAWatchedFile(int size, int saves)
    {
        Result result = await RunAgainstMonitorAsync(size, saves, maxPauseMs: 0);
        Report($"collision tight-loop size={size} saves={result.Saves} blockedSaves={result.BlockedSaves} " +
               $"blockedAttempts={result.BlockedAttempts} fraction={result.Fraction:P2} elapsed={result.Elapsed.TotalMilliseconds:F0} ms");

        // A continuous burst is still probed every MaxDelay (400 ms) so the view stays live, and such a probe can collide;
        // measured 0-0.13% (1 KB) and 0-2.5% (10 MB, 1 of 40). The bound is loose so it only catches a probe that holds the
        // file for most of the time.
        Assert.True(result.Fraction < 0.25, $"{result.BlockedSaves} of {result.Saves} saves were blocked");
    }

    [Theory]
    [InlineData(SmallBytes, 30)]
    [InlineData(LargeBytes, 30)]
    public async Task AgentSavingAtARandomPace_AgainstAWatchedFile(int size, int saves)
    {
        Result result = await RunAgainstMonitorAsync(size, saves, maxPauseMs: 100);
        Report($"collision random-pace size={size} saves={result.Saves} blockedSaves={result.BlockedSaves} " +
               $"blockedAttempts={result.BlockedAttempts} fraction={result.Fraction:P2} elapsed={result.Elapsed.TotalMilliseconds:F0} ms");

        // Before folio-53e a 10 MB file had 13-23% of these saves blocked (ADR 0375); since then 0 in every run measured.
        // 10% leaves room for a slow or busy machine and still fails if the probe goes back to reading during the save.
        Assert.True(result.Fraction < 0.10, $"{result.BlockedSaves} of {result.Saves} saves were blocked");
    }

    [Theory]
    [InlineData(SmallBytes)]
    [InlineData(LargeBytes)]
    public void HoldTime_OfOneProbeReadAndOneStat(int size)
    {
        using var temp = new TempDirectory();
        string target = temp.File("held.md");
        byte[] content = Content(size, 0);
        File.WriteAllBytes(target, content);
        IFileSystemAccess fs = PhysicalFileSystemAccess.Instance;

        foreach ((string name, Action op) in new (string, Action)[]
                 {
                     ("probe-read", () => fs.Read(target, long.MaxValue, size, Ct)),
                     ("stat", () => fs.Stat(target)),
                 })
        {
            TimeSpan duration = TimeSpan.FromMilliseconds(size > SmallBytes ? 1500 : 600);
            (long ops, int renames, int blocked, TimeSpan elapsed) = RaceRenamesAgainst(target, content, op, duration);
            double fraction = renames == 0 ? 0 : (double)blocked / renames;
            double perOpUs = ops == 0 ? 0 : elapsed.TotalMicroseconds / ops;
            Report($"hold {name} size={size} ops={ops} perOp={perOpUs:F1} us renames={renames} refusedAtFirstAttempt={blocked} " +
                   $"fraction={fraction:P2} estimatedHold={fraction * perOpUs:F1} us");
        }
    }

    private sealed record Result(int Saves, int BlockedSaves, int BlockedAttempts, TimeSpan Elapsed)
    {
        public double Fraction => Saves == 0 ? 0 : (double)BlockedSaves / Saves;
    }

    private static byte[] Content(int size, int version)
    {
        var bytes = new byte[size];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)('a' + ((i + version) % 26));
        }

        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), version);
        return bytes;
    }

    private static async Task<Result> RunAgainstMonitorAsync(int size, int saves, int maxPauseMs)
    {
        using var temp = new TempDirectory();
        string target = temp.File("watched.md");
        byte[] first = Content(size, 0);
        await File.WriteAllBytesAsync(target, first, Ct);

        await using var monitor = new FileChangeMonitor();
        string? lastHash = null;
        var drained = Task.Run(
            async () =>
            {
                await foreach (ChangeEvent e in monitor.Events.ReadAllAsync(Ct))
                {
                    if (e is FileChange { Content: { } c })
                    {
                        Volatile.Write(ref lastHash, c.Sha256);
                    }
                }
            },
            Ct);
        using IDisposable watch = monitor.WatchFile(target, ContentHash.Compute(first));
        await monitor.FlushAsync().WaitAsync(SettleTimeout, Ct);
        await Task.Delay(300, Ct); // Let the initial probe finish.

        var random = new Random(53);
        int blockedSaves = 0, blockedAttempts = 0;
        string tmp = temp.File("watched.md.agent.tmp");
        byte[] last = first;
        var clock = Stopwatch.StartNew();
        for (int i = 1; i <= saves; i++)
        {
            last = Content(size, i);
            File.WriteAllBytes(tmp, last);
            bool blocked = false;
            while (true)
            {
                try
                {
                    File.Move(tmp, target, overwrite: true);
                    break;
                }
                catch (UnauthorizedAccessException)
                {
                    blocked = true;
                    blockedAttempts++;
                    Thread.Sleep(1); // A robust agent retries; this one counts the refusal and then retries too.
                }
            }

            if (blocked)
            {
                blockedSaves++;
            }

            if (maxPauseMs > 0)
            {
                Thread.Sleep(random.Next(maxPauseMs + 1));
            }
        }

        clock.Stop();
        string finalHash = ContentHash.Compute(last);
        var settle = Stopwatch.StartNew();
        while (Volatile.Read(ref lastHash) != finalHash && settle.Elapsed < SettleTimeout)
        {
            await Task.Delay(20, Ct);
        }

        Assert.Equal(finalHash, Volatile.Read(ref lastHash)); // The monitor lands on the final content.
        return new Result(saves, blockedSaves, blockedAttempts, clock.Elapsed);
    }

    private static (long Ops, int Renames, int Blocked, TimeSpan Elapsed) RaceRenamesAgainst(string target, byte[] content, Action op, TimeSpan duration)
    {
        using var stop = new CancellationTokenSource();
        long ops = 0;
        var clock = Stopwatch.StartNew();
        var reader = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                op();
                ops++;
            }
        });
        reader.Start();
        string tmp = target + ".race.tmp";
        var random = new Random(375);
        int renames = 0, blocked = 0;
        while (clock.Elapsed < duration)
        {
            File.WriteAllBytes(tmp, content);
            Thread.SpinWait(random.Next(1, 20_000)); // Decorrelate the rename from the reader's loop.
            bool first = true;
            while (true)
            {
                try
                {
                    File.Move(tmp, target, overwrite: true);
                    renames++;
                    break;
                }
                catch (UnauthorizedAccessException)
                {
                    // Only the first attempt counts: it lands at a random moment of the reader's loop, so the share of refused
                    // first attempts is the share of time the file is open. Retries land right after a refusal and would not.
                    if (first)
                    {
                        blocked++;
                        first = false;
                    }
                }
            }
        }

        stop.Cancel();
        reader.Join();
        clock.Stop();
        return (ops, renames, blocked, clock.Elapsed);
    }
}
