using System.Text;
using Folio.Core.SessionBridge;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary><see cref="JsonLineReader"/>: line ends, a last line without one, too-long lines, and reads split anywhere.</summary>
public sealed class JsonLineReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<string>> ReadAllAsync(Stream stream, int max = 16)
    {
        var reader = new JsonLineReader(stream, max);
        var lines = new List<string>();
        while (true)
        {
            LineRead read = await reader.ReadLineAsync(Ct);
            if (read.Kind == LineReadKind.End)
            {
                return lines;
            }

            lines.Add(read.Kind == LineReadKind.TooLong ? "<too long>" : Encoding.UTF8.GetString(read.Bytes.Span));
        }
    }

    [Fact]
    public async Task Lines_EndWithLfOrCrLf_AndTheLastNeedsNoLineEnd()
    {
        List<string> lines = await ReadAllAsync(new MemoryStream(Encoding.UTF8.GetBytes("one\r\ntwo\n\nlast")));

        Assert.Equal(["one", "two", "", "last"], lines);
    }

    [Fact]
    public async Task EmptyInput_EndsAtOnce()
    {
        Assert.Empty(await ReadAllAsync(new MemoryStream()));
    }

    [Fact]
    public async Task ATooLongLine_IsSkippedToItsEnd_AndReadingGoesOn()
    {
        string input = "short\n" + new string('x', 40) + "\nnext\n" + new string('y', 17) + "\r\n" + new string('z', 16) + "\r\n" + new string('w', 30);

        List<string> lines = await ReadAllAsync(new MemoryStream(Encoding.UTF8.GetBytes(input)));

        Assert.Equal(["short", "<too long>", "next", "<too long>", new string('z', 16), "<too long>"], lines);
    }

    [Fact]
    public async Task ReadsSplitAtEveryByte_GiveTheSameLines()
    {
        byte[] input = Encoding.UTF8.GetBytes("ab\r\ncd\n" + new string('q', 20) + "\nef");

        List<string> lines = await ReadAllAsync(new OneByteStream(input));

        Assert.Equal(["ab", "cd", "<too long>", "ef"], lines);
    }

    /// <summary>Returns one byte per read.</summary>
    private sealed class OneByteStream(byte[] data) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= data.Length || count == 0)
            {
                return 0;
            }

            buffer[offset] = data[_position++];
            return 1;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
