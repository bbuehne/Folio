using System.Text;
using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Ipc;

/// <summary>A channel reads one message at a time: a second receive while the first is pending would split the pipe's bytes
/// between two readers, so it is refused (folio-8dv).</summary>
public sealed class IpcChannelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASecondReceive_WhileTheFirstIsPending_IsRefused_AndTheFirstStillGetsTheMessage()
    {
        var stream = new HeldStream();
        var channel = new IpcChannel(stream, 1000);

        Task<IpcMessage?> first = channel.ReceiveAsync(Ct);
        Assert.False(first.IsCompleted);

        await Assert.ThrowsAsync<InvalidOperationException>(() => channel.ReceiveAsync(Ct));

        byte[] body = Encoding.UTF8.GetBytes("""{"v":1,"type":"probe","payload":{}}""");
        stream.Release([.. IpcTestSupport.Header((uint)body.Length), .. body]);
        IpcMessage? message = await first.WaitAsync(IpcTestSupport.Guard, Ct);
        Assert.Equal("probe", message?.Type);

        // Once the first read is done, the next one is allowed (and sees the end of the stream).
        Assert.Null(await channel.ReceiveAsync(Ct).WaitAsync(IpcTestSupport.Guard, Ct));
    }

    [Fact]
    public async Task AReceiveThatFailed_DoesNotBlockTheNextOne()
    {
        var stream = new HeldStream();
        var channel = new IpcChannel(stream, 1000);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Task<IpcMessage?> first = channel.ReceiveAsync(cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        Task<IpcMessage?> next = channel.ReceiveAsync(Ct);
        stream.Release([]);
        Assert.Null(await next.WaitAsync(IpcTestSupport.Guard, Ct));
    }

    /// <summary>Reads wait until the test releases the stream's bytes; then it reads them out and ends.</summary>
    private sealed class HeldStream : Stream
    {
        private readonly TaskCompletionSource<byte[]> _bytes = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private byte[]? _data;
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public void Release(byte[] data) => _bytes.TrySetResult(data);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _data ??= await _bytes.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            int count = Math.Min(buffer.Length, _data.Length - _position);
            _data.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
