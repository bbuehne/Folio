using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Text;

namespace Folio.Core.Bridge;

/// <summary>
/// Splits a payload's JSON into <c>transfer.chunk</c> slices (ADR 0024, ADR 0045). A slice never
/// ends between the two halves of a surrogate pair, so every chunk is a well-formed string; the
/// page side (<c>transfer.ts</c>) splits identically, which the contract fixtures check.
/// </summary>
public static class TransferSplitter
{
    public static (TransferRef Ref, IReadOnlyList<TransferChunk> Chunks) Split(string payloadJson, string transferId, int chunkChars)
    {
        ArgumentNullException.ThrowIfNull(payloadJson);
        ArgumentException.ThrowIfNullOrEmpty(transferId);
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkChars, 2);
        ArgumentOutOfRangeException.ThrowIfZero(payloadJson.Length);

        var chunks = new List<TransferChunk>();
        for (int start = 0; start < payloadJson.Length;)
        {
            int end = Math.Min(start + chunkChars, payloadJson.Length);
            if (end < payloadJson.Length && char.IsHighSurrogate(payloadJson[end - 1]) && char.IsLowSurrogate(payloadJson[end]))
            {
                end--;
            }

            chunks.Add(new TransferChunk { TransferId = transferId, Index = chunks.Count, Data = payloadJson[start..end] });
            start = end;
        }

        var reference = new TransferRef
        {
            TransferId = transferId,
            TotalLength = payloadJson.Length,
            ChunkCount = chunks.Count,
            Sha256 = Sha256Hex(payloadJson),
        };
        return (reference, chunks);
    }

    /// <summary>SHA-256 of the UTF-8 bytes of <paramref name="text"/>, lowercase hex.</summary>
    public static string Sha256Hex(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));
}

/// <summary>What happened to a transfer after a chunk or a timeout.</summary>
public enum TransferStatus
{
    /// <summary>More chunks are needed.</summary>
    Pending,

    /// <summary>All chunks arrived and length and SHA-256 match; <see cref="TransferUpdate.PayloadUtf8"/> is set.</summary>
    Completed,

    /// <summary>The transfer is dropped; <see cref="TransferUpdate.Error"/> says why.</summary>
    Failed,

    /// <summary>The chunk belongs to no open transfer (late, unknown, or already failed); it is dropped.</summary>
    Ignored,
}

/// <summary>The state of a transfer after <see cref="TransferAssembler.Add"/> or <see cref="TransferAssembler.Expire"/>.</summary>
/// <param name="Status">What happened.</param>
/// <param name="TransferId">The transfer.</param>
/// <param name="PayloadUtf8">
/// <see cref="TransferStatus.Completed"/>: the reassembled JSON text as UTF-8, in one exactly sized array of its own (not
/// pooled, folio-8gx.10). These are the bytes the SHA-256 was checked against.
/// </param>
/// <param name="Error">Why the transfer failed.</param>
public sealed record TransferUpdate(TransferStatus Status, string TransferId, byte[]? PayloadUtf8 = null, BridgeError? Error = null)
{
    /// <summary>
    /// The reassembled JSON text as a string (decoded from <see cref="PayloadUtf8"/> on every call; for tests and diagnostics, the
    /// endpoint parses the bytes).
    /// </summary>
    public string? PayloadJson => PayloadUtf8 is null ? null : Encoding.UTF8.GetString(PayloadUtf8);
}

/// <summary>
/// Reassembles incoming chunked payloads. Not thread-safe: the endpoint uses it from its single
/// processing loop. Timeouts are driven by the caller through <see cref="Expire"/>.
/// </summary>
public sealed class TransferAssembler
{
    private readonly Dictionary<string, Incoming> _open = new(StringComparer.Ordinal);
    private readonly int _chunkChars;
    private readonly int _maxTransferChars;
    private readonly int _maxConcurrent;
    private long _bufferedChars;

    public TransferAssembler(int chunkChars, int maxTransferChars, int maxConcurrent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkChars, 2);
        _chunkChars = chunkChars;
        _maxTransferChars = maxTransferChars;
        _maxConcurrent = maxConcurrent;
    }

    public int OpenCount => _open.Count;

    /// <summary>Opens a transfer for a carrier envelope. Returns an error if it cannot be accepted.</summary>
    public BridgeError? Begin(TransferRef transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        if (_open.ContainsKey(transfer.TransferId))
        {
            return Error(ErrorCode.BadRequest, $"Transfer '{transfer.TransferId}' is already open.");
        }

        if (transfer.TotalLength > _maxTransferChars || _bufferedChars + transfer.TotalLength > _maxTransferChars)
        {
            return Error(ErrorCode.TooLarge, $"Transfer of {transfer.TotalLength} characters exceeds the limit of {_maxTransferChars}.");
        }

        if (_open.Count >= _maxConcurrent)
        {
            return Error(ErrorCode.TooLarge, $"More than {_maxConcurrent} transfers are open.");
        }

        // Every chunk but the last holds chunkChars - 1 or chunkChars units (surrogate rule).
        long maxChunks = (transfer.TotalLength + _chunkChars - 2) / (_chunkChars - 1);
        long minChunks = (transfer.TotalLength + _chunkChars - 1) / _chunkChars;
        if (transfer.ChunkCount < minChunks || transfer.ChunkCount > maxChunks)
        {
            return Error(ErrorCode.BadRequest, $"Transfer chunkCount {transfer.ChunkCount} does not fit totalLength {transfer.TotalLength}.");
        }

        _open.Add(transfer.TransferId, new Incoming(transfer));
        _bufferedChars += transfer.TotalLength;
        return null;
    }

    /// <summary>Adds one chunk; chunks may arrive in any order.</summary>
    public TransferUpdate Add(TransferChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        if (!_open.TryGetValue(chunk.TransferId, out Incoming? incoming))
        {
            return new TransferUpdate(TransferStatus.Ignored, chunk.TransferId);
        }

        TransferRef reference = incoming.Reference;
        if (chunk.Index < 0 || chunk.Index >= reference.ChunkCount)
        {
            return Fail(chunk.TransferId, ErrorCode.BadRequest, $"Chunk index {chunk.Index} is outside 0..{reference.ChunkCount - 1}.");
        }

        if (chunk.Data.Length == 0 || chunk.Data.Length > _chunkChars)
        {
            return Fail(chunk.TransferId, ErrorCode.BadRequest, $"Chunk {chunk.Index} has {chunk.Data.Length} characters.");
        }

        if (!incoming.Chunks.TryAdd(chunk.Index, chunk.Data))
        {
            return Fail(chunk.TransferId, ErrorCode.BadRequest, $"Chunk {chunk.Index} arrived twice.");
        }

        incoming.ReceivedChars += chunk.Data.Length;
        if (incoming.ReceivedChars > reference.TotalLength)
        {
            return Fail(chunk.TransferId, ErrorCode.BadRequest, "Chunks are longer than totalLength.");
        }

        if (incoming.Chunks.Count < reference.ChunkCount)
        {
            return new TransferUpdate(TransferStatus.Pending, chunk.TransferId);
        }

        Close(chunk.TransferId);
        if (incoming.ReceivedChars != reference.TotalLength)
        {
            return new TransferUpdate(TransferStatus.Failed, chunk.TransferId, Error: Error(
                ErrorCode.BadRequest, $"Reassembled length {incoming.ReceivedChars} differs from totalLength {reference.TotalLength}."));
        }

        // Straight from the chunks to one exactly sized UTF-8 array (folio-8gx.10): no joined string, no second UTF-8 copy for the
        // hash, nothing rented. A stateful encoder gives exactly Encoding.UTF8.GetBytes of the joined text, also when a pair spans
        // two chunks or a surrogate is unpaired (replaced by U+FFFD, as the page's TextEncoder does for its hash).
        string[] parts = new string[reference.ChunkCount];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = incoming.Chunks[i];
        }

        incoming.Chunks.Clear();
        byte[] utf8 = Utf8Join(parts);
        if (!string.Equals(ContentHash.Compute(utf8), reference.Sha256, StringComparison.Ordinal))
        {
            return new TransferUpdate(TransferStatus.Failed, chunk.TransferId, Error: Error(
                ErrorCode.BadRequest, "Reassembled payload does not match its SHA-256."));
        }

        if (HasUnpairedSurrogate(parts))
        {
            // The page's JSON.stringify escapes lone surrogates, so raw ones mean a frame not built by Folio's client. The joined
            // string could not be parsed before either (System.Text.Json refuses invalid UTF-16); now it is refused here.
            return new TransferUpdate(TransferStatus.Failed, chunk.TransferId, Error: Error(
                ErrorCode.BadRequest, "Reassembled payload is not valid UTF-16 text (unpaired surrogate)."));
        }

        return new TransferUpdate(TransferStatus.Completed, chunk.TransferId, utf8);
    }

    /// <summary>The UTF-8 bytes of the concatenation of <paramref name="parts"/>, exactly as <c>Encoding.UTF8.GetBytes(string.Concat(parts))</c>.</summary>
    internal static byte[] Utf8Join(IReadOnlyList<string> parts)
    {
        // Encoder.GetByteCount does not carry a high surrogate over to the next call, so the size is counted here: a pair is 4
        // bytes wherever it is split, an unpaired surrogate becomes U+FFFD (3 bytes), as the encoder below writes them.
        long count = 0;
        bool pendingHigh = false;
        foreach (string part in parts)
        {
            foreach (char c in part)
            {
                if (pendingHigh)
                {
                    pendingHigh = false;
                    if (char.IsLowSurrogate(c))
                    {
                        count += 4;
                        continue;
                    }

                    count += 3;
                }

                if (char.IsHighSurrogate(c))
                {
                    pendingHigh = true;
                }
                else
                {
                    count += c < 0x80 ? 1 : c < 0x800 ? 2 : 3; // a lone low surrogate is U+FFFD, 3 bytes
                }
            }
        }

        if (pendingHigh)
        {
            count += 3;
        }

        if (count > Array.MaxLength)
        {
            throw new InvalidOperationException("The reassembled payload is too long.");
        }

        Encoder encoder = Encoding.UTF8.GetEncoder();
        byte[] bytes = GC.AllocateUninitializedArray<byte>((int)count);
        int at = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            at += encoder.GetBytes(parts[i], bytes.AsSpan(at), flush: i == parts.Count - 1);
        }

        return at == bytes.Length ? bytes : throw new InvalidOperationException("UTF-8 length mismatch while reassembling.");
    }

    /// <summary>True when the concatenation of <paramref name="parts"/> has a surrogate without its partner.</summary>
    internal static bool HasUnpairedSurrogate(IReadOnlyList<string> parts)
    {
        bool pendingHigh = false;
        foreach (string part in parts)
        {
            foreach (char c in part)
            {
                if (pendingHigh)
                {
                    pendingHigh = false;
                    if (char.IsLowSurrogate(c))
                    {
                        continue;
                    }

                    return true;
                }

                if (char.IsHighSurrogate(c))
                {
                    pendingHigh = true;
                }
                else if (char.IsLowSurrogate(c))
                {
                    return true;
                }
            }
        }

        return pendingHigh;
    }

    /// <summary>Fails an open transfer because no chunk arrived in time. Returns null if it is not open.</summary>
    public TransferUpdate? Expire(string transferId) =>
        _open.ContainsKey(transferId)
            ? Fail(transferId, ErrorCode.Timeout, "Chunks stopped arriving before the transfer completed.")
            : null;

    /// <summary>Drops every open transfer (page reload, endpoint disposal).</summary>
    public void Clear()
    {
        _open.Clear();
        _bufferedChars = 0;
    }

    private TransferUpdate Fail(string transferId, ErrorCode code, string message)
    {
        Close(transferId);
        return new TransferUpdate(TransferStatus.Failed, transferId, Error: Error(code, message));
    }

    private void Close(string transferId)
    {
        if (_open.Remove(transferId, out Incoming? incoming))
        {
            _bufferedChars -= incoming.Reference.TotalLength;
        }
    }

    private static BridgeError Error(ErrorCode code, string message) => new() { Code = code, Message = message };

    private sealed class Incoming(TransferRef reference)
    {
        public TransferRef Reference { get; } = reference;

        public Dictionary<long, string> Chunks { get; } = [];

        public long ReceivedChars { get; set; }
    }
}
