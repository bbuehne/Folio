using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Xunit;

namespace Folio.Core.Tests.Bridge;

public class TransferTests
{
    private static TransferAssembler NewAssembler(int chunkChars = 8) => new(chunkChars, 1 << 20, 4);

    [Fact]
    public void Split_and_reassemble_round_trips_with_surrogate_pairs_at_every_boundary()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 50; i++) sb.Append('x', i % 3).Append("\U0001F600").Append("\r\n\"\\é");
        string payload = sb.ToString();

        foreach (int chunkChars in new[] { 2, 3, 7, 8, 64 })
        {
            (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split(payload, "t", chunkChars);
            Assert.All(chunks, c => Assert.InRange(c.Data.Length, 1, chunkChars));
            Assert.All(chunks, c => Assert.False(char.IsHighSurrogate(c.Data[^1]), "chunk ends inside a surrogate pair"));
            Assert.Equal(payload, string.Concat(chunks.Select(c => c.Data)));

            TransferAssembler assembler = NewAssembler(chunkChars);
            Assert.Null(assembler.Begin(reference));
            TransferUpdate last = null!;
            foreach (TransferChunk chunk in chunks) last = assembler.Add(chunk);
            Assert.Equal(TransferStatus.Completed, last.Status);
            Assert.Equal(payload, last.PayloadJson);
            Assert.Equal(0, assembler.OpenCount);
        }
    }

    [Fact]
    public void Reordered_chunks_reassemble()
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split("abcdefghijklmnopqrstuvwxyz0123456789", "t", 8);
        TransferAssembler assembler = NewAssembler();
        Assert.Null(assembler.Begin(reference));
        TransferUpdate? last = null;
        foreach (TransferChunk chunk in chunks.Reverse()) last = assembler.Add(chunk);
        Assert.Equal(TransferStatus.Completed, last!.Status);
        Assert.Equal("abcdefghijklmnopqrstuvwxyz0123456789", last.PayloadJson);
    }

    [Fact]
    public void Corrupted_chunk_fails_the_sha256_check()
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split("abcdefghijklmnopqrstuvwxyz", "t", 8);
        TransferAssembler assembler = NewAssembler();
        Assert.Null(assembler.Begin(reference));
        TransferUpdate last = null!;
        for (int i = 0; i < chunks.Count; i++)
        {
            TransferChunk chunk = i == 1 ? chunks[i] with { Data = "IJKLMNOP" } : chunks[i];
            last = assembler.Add(chunk);
        }

        Assert.Equal(TransferStatus.Failed, last.Status);
        Assert.Equal(ErrorCode.BadRequest, last.Error!.Code);
        Assert.Contains("SHA-256", last.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Chunk_of_wrong_length_fails()
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split("abcdefghijklmnop", "t", 8);
        TransferAssembler assembler = NewAssembler();
        Assert.Null(assembler.Begin(reference));
        Assert.Equal(TransferStatus.Pending, assembler.Add(chunks[0]).Status);
        TransferUpdate update = assembler.Add(chunks[1] with { Data = "short" });
        Assert.Equal(TransferStatus.Failed, update.Status);
    }

    [Fact]
    public void Missing_chunk_stays_pending_until_expired_with_timeout()
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split("abcdefghijklmnopqrstuvwx", "t", 8);
        TransferAssembler assembler = NewAssembler();
        Assert.Null(assembler.Begin(reference));
        Assert.Equal(TransferStatus.Pending, assembler.Add(chunks[0]).Status);
        Assert.Equal(TransferStatus.Pending, assembler.Add(chunks[2]).Status);

        TransferUpdate? expired = assembler.Expire("t");
        Assert.Equal(TransferStatus.Failed, expired!.Status);
        Assert.Equal(ErrorCode.Timeout, expired.Error!.Code);
        Assert.Equal(TransferStatus.Ignored, assembler.Add(chunks[1]).Status); // late chunk is dropped
        Assert.Null(assembler.Expire("t"));
    }

    [Fact]
    public void Duplicate_and_out_of_range_chunks_fail()
    {
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split("abcdefghijklmnop", "t", 8);
        TransferAssembler assembler = NewAssembler();
        Assert.Null(assembler.Begin(reference));
        assembler.Add(chunks[0]);
        Assert.Equal(TransferStatus.Failed, assembler.Add(chunks[0]).Status);

        Assert.Null(assembler.Begin(reference));
        Assert.Equal(TransferStatus.Failed, assembler.Add(chunks[0] with { Index = 5 }).Status);
    }

    [Fact]
    public void Begin_refuses_duplicate_ids_oversized_transfers_and_too_many_open()
    {
        TransferAssembler assembler = new(8, 100, 2);
        TransferRef Ref(string id, long total) => new()
        {
            TransferId = id, TotalLength = total, ChunkCount = (total + 7) / 8, Sha256 = new string('0', 64),
        };

        Assert.Null(assembler.Begin(Ref("a", 40)));
        Assert.Equal(ErrorCode.BadRequest, assembler.Begin(Ref("a", 40))!.Code);
        Assert.Equal(ErrorCode.TooLarge, assembler.Begin(Ref("b", 101))!.Code);
        Assert.Equal(ErrorCode.TooLarge, assembler.Begin(Ref("b", 61))!.Code); // 40 + 61 buffered > 100
        Assert.Null(assembler.Begin(Ref("b", 60)));
        Assert.Equal(ErrorCode.TooLarge, assembler.Begin(Ref("c", 1))!.Code); // more than 2 open
        Assert.Equal(ErrorCode.BadRequest, new TransferAssembler(8, 100, 2).Begin(Ref("d", 40) with { ChunkCount = 40 })!.Code);
    }

    [Fact]
    public void Ignores_chunks_of_unknown_transfers()
    {
        Assert.Equal(TransferStatus.Ignored, NewAssembler().Add(new TransferChunk { TransferId = "nope", Index = 0, Data = "x" }).Status);
    }
}
