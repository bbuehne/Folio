using System.Text;
using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Ipc;

public sealed class IpcFramingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WriteThenRead_RoundTripsSeveralFrames()
    {
        using var stream = new MemoryStream();
        await IpcFraming.WriteFrameAsync(stream, "first"u8.ToArray(), 100, Ct);
        await IpcFraming.WriteFrameAsync(stream, Encoding.UTF8.GetBytes("zweite é"), 100, Ct);
        stream.Position = 0;

        Assert.Equal("first", Encoding.UTF8.GetString((await IpcFraming.ReadFrameAsync(stream, 100, Ct))!));
        Assert.Equal("zweite é", Encoding.UTF8.GetString((await IpcFraming.ReadFrameAsync(stream, 100, Ct))!));
        Assert.Null(await IpcFraming.ReadFrameAsync(stream, 100, Ct));
    }

    [Fact]
    public async Task Header_IsLittleEndianLength()
    {
        using var stream = new MemoryStream();
        await IpcFraming.WriteFrameAsync(stream, new byte[258], 1000, Ct);

        Assert.Equal(new byte[] { 2, 1, 0, 0 }, stream.ToArray()[..4]);
        Assert.Equal(262, stream.Length);
    }

    [Fact]
    public async Task EmptyStream_ReturnsNull()
    {
        using var stream = new MemoryStream();

        Assert.Null(await IpcFraming.ReadFrameAsync(stream, 100, Ct));
    }

    [Fact]
    public async Task PartialHeader_IsMalformed()
    {
        using var stream = new MemoryStream([5, 0]);

        var ex = await Assert.ThrowsAsync<IpcProtocolException>(async () => await IpcFraming.ReadFrameAsync(stream, 100, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.Malformed, ex.Code);
    }

    [Fact]
    public async Task TruncatedBody_IsMalformed()
    {
        using var stream = new MemoryStream([10, 0, 0, 0, 1, 2, 3]);

        var ex = await Assert.ThrowsAsync<IpcProtocolException>(async () => await IpcFraming.ReadFrameAsync(stream, 100, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.Malformed, ex.Code);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(101u)]
    [InlineData(uint.MaxValue)]
    public async Task LengthOutsideRange_IsRejectedWithoutReadingTheBody(uint length)
    {
        using var stream = new MemoryStream([.. IpcTestSupport.Header(length), 1, 2, 3]);

        var ex = await Assert.ThrowsAsync<IpcProtocolException>(async () => await IpcFraming.ReadFrameAsync(stream, 100, Ct));
        Assert.Equal(IpcProtocol.ErrorCodes.MessageTooLarge, ex.Code);
        Assert.Equal(4, stream.Position);
    }

    [Fact]
    public async Task LengthAtTheLimit_IsAccepted()
    {
        using var stream = new MemoryStream([.. IpcTestSupport.Header(100), .. new byte[100]]);

        Assert.Equal(100, (await IpcFraming.ReadFrameAsync(stream, 100, Ct))!.Length);
    }

    [Fact]
    public async Task Write_RejectsEmptyAndOversizedBodies()
    {
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await IpcFraming.WriteFrameAsync(stream, ReadOnlyMemory<byte>.Empty, 100, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await IpcFraming.WriteFrameAsync(stream, new byte[101], 100, Ct));
        Assert.Equal(0, stream.Length);
    }
}
