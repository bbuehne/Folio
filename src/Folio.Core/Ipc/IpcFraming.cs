using System.Buffers.Binary;

namespace Folio.Core.Ipc;

/// <summary>Length-prefixed frames: 4-byte little-endian length, then the body (IpcProtocol).</summary>
public static class IpcFraming
{
    private const int HeaderBytes = 4;

    /// <summary>Reads one frame body.</summary>
    /// <returns>The body, or null when the stream ended cleanly before the first header byte.</returns>
    /// <exception cref="IpcProtocolException">Length 0 or above <paramref name="maxBytes"/>
    /// (code <c>messageTooLarge</c>), or the stream ended inside a frame (code <c>malformed</c>).
    /// An oversized body is not read; the caller should close the stream.</exception>
    public static async ValueTask<byte[]?> ReadFrameAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        byte[] header = new byte[HeaderBytes];
        int read = await stream.ReadAtLeastAsync(header, HeaderBytes, throwOnEndOfStream: false, cancellationToken)
            .ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < HeaderBytes)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, "The stream ended inside a frame header.");
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length == 0 || length > (uint)maxBytes)
        {
            throw new IpcProtocolException(
                IpcProtocol.ErrorCodes.MessageTooLarge,
                $"Frame length {length} is outside the allowed range 1..{maxBytes}.");
        }

        byte[] body = new byte[length];
        read = await stream.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, cancellationToken)
            .ConfigureAwait(false);
        if (read < body.Length)
        {
            throw new IpcProtocolException(
                IpcProtocol.ErrorCodes.Malformed, $"The stream ended after {read} of {length} frame bytes.");
        }

        return body;
    }

    /// <summary>Writes one frame (header and body in a single write) and flushes.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The body is empty or above <paramref name="maxBytes"/>.</exception>
    public static async ValueTask WriteFrameAsync(
        Stream stream, ReadOnlyMemory<byte> body, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (body.Length == 0 || body.Length > maxBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(body), body.Length, $"A frame body must be 1..{maxBytes} bytes.");
        }

        byte[] frame = new byte[HeaderBytes + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame.AsMemory(HeaderBytes));
        await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
