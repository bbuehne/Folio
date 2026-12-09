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

    /// <summary>All chunks arrived and length and SHA-256 match; <see cref="TransferUpdate.PayloadJson"/> is set.</summary>
    Completed,

    /// <summary>The transfer is dropped; <see cref="TransferUpdate.Error"/> says why.</summary>
    Failed,

    /// <summary>The chunk belongs to no open transfer (late, unknown, or already failed); it is dropped.</summary>
    Ignored,
}

public sealed record TransferUpdate(TransferStatus Status, string TransferId, string? PayloadJson = null, BridgeError? Error = null);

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

        var builder = new StringBuilder((int)reference.TotalLength);
        for (int i = 0; i < reference.ChunkCount; i++)
        {
            builder.Append(incoming.Chunks[i]);
        }

        string payload = builder.ToString();
        Close(chunk.TransferId);
        if (payload.Length != reference.TotalLength)
        {
            return new TransferUpdate(TransferStatus.Failed, chunk.TransferId, Error: Error(
                ErrorCode.BadRequest, $"Reassembled length {payload.Length} differs from totalLength {reference.TotalLength}."));
        }

        if (!string.Equals(TransferSplitter.Sha256Hex(payload), reference.Sha256, StringComparison.Ordinal))
        {
            return new TransferUpdate(TransferStatus.Failed, chunk.TransferId, Error: Error(
                ErrorCode.BadRequest, "Reassembled payload does not match its SHA-256."));
        }

        return new TransferUpdate(TransferStatus.Completed, chunk.TransferId, payload);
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
