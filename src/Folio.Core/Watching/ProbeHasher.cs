using System.Security.Cryptography;

namespace Folio.Core.Watching;

/// <summary>
/// The SHA-256 state of the bytes a probe last hashed for one watched file, kept while the file grows (folio-a0n.5, ADR 0846
/// addendum). Invariant: <see cref="State"/> has consumed exactly <see cref="Bytes"/>, and <see cref="Sha256"/> is its hash.
/// </summary>
internal sealed class HashCursor(ReadOnlyMemory<byte> bytes, IncrementalHash state, string sha256, DateTimeOffset grewAt) : IDisposable
{
    /// <summary>Exactly the bytes <see cref="State"/> has consumed (the same memory the event carried; never written to).</summary>
    public ReadOnlyMemory<byte> Bytes { get; } = bytes;

    public IncrementalHash State { get; } = state;

    /// <summary>SHA-256 of <see cref="Bytes"/>, 64 lowercase hex characters.</summary>
    public string Sha256 { get; } = sha256;

    /// <summary>When a read last found the file longer than the cursor (the retention is measured from here).</summary>
    public DateTimeOffset GrewAt { get; } = grewAt;

    public void Dispose() => State.Dispose();
}

/// <summary>
/// Hashes what a probe read (folio-a0n.5, ADR 0846 addendum). The hash is always the SHA-256 of exactly the bytes read: when the
/// file's first bytes are byte-for-byte the bytes the kept <see cref="HashCursor"/> hashed (compared, not trusted from the
/// length), only the bytes after them are hashed, by continuing the kept state; otherwise everything is hashed again. Either way
/// the snapshot also gets the hash of the part the monitor knew before (<see cref="FileContentSnapshot.Prefix"/>) without a
/// second pass, for the append check. Single-threaded, like the engine that owns it.
/// </summary>
internal sealed class ProbeHasher
{
    /// <summary>Bytes fed to SHA-256 so far (a test seam: a growing file must not be hashed whole on every write).</summary>
    public long HashedBytes { get; private set; }

    /// <summary>
    /// Hashes <paramref name="read"/> and updates <paramref name="cursor"/>: kept (and moved to these bytes) while the file
    /// grows, dropped when it was rewritten, shrank or was read for the first time.
    /// </summary>
    /// <param name="cursor">The file's kept state, or null; replaced or cleared here.</param>
    /// <param name="read">What the probe read.</param>
    /// <param name="knownLength">The length the monitor knew before this read (-1 when unknown).</param>
    /// <param name="now">The engine's clock.</param>
    public FileContentSnapshot Hash(ref HashCursor? cursor, ReadContent read, long knownLength, DateTimeOffset now)
    {
        HashCursor? previous = cursor;
        cursor = null; // Whatever happens below, a cursor whose state does not match its bytes is never kept.
        if (read.Bytes is not { } memory)
        {
            previous?.Dispose();
            return new FileContentSnapshot(
                read.StreamedSha256 ?? throw new InvalidOperationException("A read without bytes carries its streamed hash."),
                read.Length,
                read.LastWriteTimeUtc,
                null);
        }

        ReadOnlySpan<byte> bytes = memory.Span;
        if (previous is not null
            && bytes.Length >= previous.Bytes.Length
            && bytes[..previous.Bytes.Length].SequenceEqual(previous.Bytes.Span))
        {
            // The first bytes are exactly the ones the state consumed: SHA-256(old + tail) is the state continued over the tail.
            var prefix = new ContentPrefix(previous.Bytes.Length, previous.Sha256);
            if (bytes.Length == previous.Bytes.Length)
            {
                cursor = previous; // Same bytes (a touch): nothing to hash; the retention clock does not restart.
                return new FileContentSnapshot(previous.Sha256, read.Length, read.LastWriteTimeUtc, memory) { Prefix = prefix };
            }

            string grown;
            try
            {
                previous.State.AppendData(bytes[previous.Bytes.Length..]);
                HashedBytes += bytes.Length - previous.Bytes.Length;
                grown = Current(previous.State);
            }
            catch
            {
                previous.Dispose();
                throw;
            }

            cursor = new HashCursor(memory, previous.State, grown, now);
            return new FileContentSnapshot(grown, read.Length, read.LastWriteTimeUtc, memory) { Prefix = prefix };
        }

        bool keep = previous is null && knownLength >= 0 && bytes.Length > knownLength;
        previous?.Dispose();

        // Everything again, in one pass that also yields the hash of the part known before (the append check's prefix).
        var state = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            ContentPrefix? known = null;
            int split = knownLength > 0 && knownLength < bytes.Length ? (int)knownLength : 0;
            if (split > 0)
            {
                state.AppendData(bytes[..split]);
                known = new ContentPrefix(split, Current(state));
            }

            state.AppendData(bytes[split..]);
            HashedBytes += bytes.Length;
            string sha256 = Current(state);
            if (keep)
            {
                cursor = new HashCursor(memory, state, sha256, now);
            }
            else
            {
                state.Dispose();
            }

            return new FileContentSnapshot(sha256, read.Length, read.LastWriteTimeUtc, memory) { Prefix = known };
        }
        catch
        {
            state.Dispose();
            throw;
        }
    }

    private static string Current(IncrementalHash state)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        state.GetCurrentHash(digest);
        return Convert.ToHexStringLower(digest);
    }
}
