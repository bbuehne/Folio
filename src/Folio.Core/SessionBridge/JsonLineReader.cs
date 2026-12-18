using System.Buffers;

namespace Folio.Core.SessionBridge;

/// <summary>What <see cref="JsonLineReader.ReadLineAsync"/> found.</summary>
public enum LineReadKind
{
    /// <summary>A line (possibly empty), without its line end.</summary>
    Line,

    /// <summary>A line longer than the limit; it was read to its end and discarded.</summary>
    TooLong,

    /// <summary>The stream ended.</summary>
    End,
}

/// <summary>One result of <see cref="JsonLineReader.ReadLineAsync"/>.</summary>
public readonly record struct LineRead(LineReadKind Kind, ReadOnlyMemory<byte> Bytes);

/// <summary>
/// Reads <c>\n</c>-terminated lines of bytes from a stream without ever holding more than the limit of one line in memory: a
/// longer line is skipped to its end and reported as <see cref="LineReadKind.TooLong"/>. A <c>\r</c> before the <c>\n</c> is
/// dropped; a last line without a line end is returned at the end of the stream. Bytes are not decoded here.
/// Not thread-safe.
/// </summary>
public sealed class JsonLineReader
{
    private readonly Stream _stream;
    private readonly int _maxLineBytes;
    private readonly byte[] _buffer = new byte[8192];
    private readonly ArrayBufferWriter<byte> _line = new();
    private int _start;
    private int _end;
    private bool _ended;

    public JsonLineReader(Stream stream, int maxLineBytes = SessionBridgeProtocol.MaxLineBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLineBytes);
        _stream = stream;
        _maxLineBytes = maxLineBytes;
    }

    /// <summary>Reads the next line. The returned bytes are valid until the next call.</summary>
    public async ValueTask<LineRead> ReadLineAsync(CancellationToken cancellationToken)
    {
        _line.ResetWrittenCount();
        bool tooLong = false;
        while (true)
        {
            if (_start == _end)
            {
                if (_ended)
                {
                    return tooLong ? new LineRead(LineReadKind.TooLong, default)
                        : _line.WrittenCount > 0 ? Finish()
                        : new LineRead(LineReadKind.End, default);
                }

                _start = 0;
                _end = await _stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (_end == 0)
                {
                    _ended = true;
                    continue;
                }
            }

            int newline = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            int take = (newline < 0 ? _end : newline) - _start;
            if (!tooLong)
            {
                // One byte of slack for a '\r' that is dropped at the end of the line.
                if (_line.WrittenCount + take > _maxLineBytes + 1)
                {
                    tooLong = true;
                    _line.ResetWrittenCount();
                }
                else
                {
                    _line.Write(_buffer.AsSpan(_start, take));
                }
            }

            if (newline < 0)
            {
                _start = _end;
                continue;
            }

            _start = newline + 1;
            if (tooLong)
            {
                return new LineRead(LineReadKind.TooLong, default);
            }

            return Finish();
        }
    }

    private LineRead Finish()
    {
        ReadOnlyMemory<byte> line = _line.WrittenMemory;
        if (line.Length > 0 && line.Span[^1] == (byte)'\r')
        {
            line = line[..^1];
        }

        return line.Length > _maxLineBytes ? new LineRead(LineReadKind.TooLong, default) : new LineRead(LineReadKind.Line, line);
    }
}
