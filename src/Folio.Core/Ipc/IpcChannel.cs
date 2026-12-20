using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Folio.Core.Ipc;

/// <summary>A received envelope; the payload is parsed later with <see cref="IpcChannel.ParsePayload"/>.</summary>
internal sealed record IpcMessage(int Version, string Type, JsonElement? Payload);

/// <summary>Sends and receives protocol envelopes over a stream (one per pipe connection).
/// One send and one receive at a time is fine. Concurrent sends are not supported; a receive started while another is still
/// pending is refused (<see cref="InvalidOperationException"/>), because two reads on one pipe split its bytes between them.</summary>
internal sealed class IpcChannel
{
    private readonly Stream _stream;
    private readonly int _maxMessageBytes;
    private int _receiving;

    public IpcChannel(Stream stream, int maxMessageBytes)
    {
        _stream = stream;
        _maxMessageBytes = maxMessageBytes;
    }

    /// <summary>Version written into outgoing envelopes; set after negotiation.</summary>
    public int Version { get; set; } = IpcProtocol.MaxVersion;

    public async Task SendAsync<T>(string type, T payload, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", Version);
            writer.WriteString("type", type);
            writer.WritePropertyName("payload");
            JsonSerializer.Serialize(writer, payload, typeInfo);
            writer.WriteEndObject();
        }

        try
        {
            await IpcFraming.WriteFrameAsync(_stream, buffer.WrittenMemory, _maxMessageBytes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            throw new IpcConnectionLostException("The other Folio process closed the connection.", ex);
        }
    }

    /// <summary>Sends an envelope whose payload is <paramref name="payloadJson"/>, one JSON object already serialized and
    /// validated by the caller (the inbox capability carries session bridge messages this way, ADR 0840).</summary>
    public async Task SendRawAsync(string type, ReadOnlyMemory<byte> payloadJson, CancellationToken cancellationToken)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", Version);
            writer.WriteString("type", type);
            writer.WritePropertyName("payload");
            writer.WriteRawValue(payloadJson.Span, skipInputValidation: false);
            writer.WriteEndObject();
        }

        try
        {
            await IpcFraming.WriteFrameAsync(_stream, buffer.WrittenMemory, _maxMessageBytes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            throw new IpcConnectionLostException("The other Folio process closed the connection.", ex);
        }
    }

    public Task SendErrorAsync(string code, string message, CancellationToken cancellationToken, int? supportedMin = null, int? supportedMax = null) =>
        SendAsync(
            IpcProtocol.MessageTypes.Error,
            new ErrorPayload { Code = code, Message = message, SupportedMinVersion = supportedMin, SupportedMaxVersion = supportedMax },
            IpcJsonContext.Default.ErrorPayload,
            cancellationToken);

    /// <summary>Receives the next envelope, or null when the peer closed the connection cleanly.</summary>
    /// <exception cref="IpcProtocolException">Bad framing or JSON.</exception>
    /// <exception cref="IpcConnectionLostException">The pipe broke.</exception>
    /// <exception cref="InvalidOperationException">Another receive on this channel has not completed yet (a caller bug: the
    /// earlier read would take bytes meant for this one, folio-8dv).</exception>
    public async Task<IpcMessage?> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _receiving, 1) != 0)
        {
            throw new InvalidOperationException("Another receive is still pending on this connection; a channel reads one message at a time.");
        }

        try
        {
            return await ReceiveCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _receiving, 0);
        }
    }

    private async Task<IpcMessage?> ReceiveCoreAsync(CancellationToken cancellationToken)
    {
        byte[]? body;
        try
        {
            body = await IpcFraming.ReadFrameAsync(_stream, _maxMessageBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            throw new IpcConnectionLostException("The other Folio process closed the connection.", ex);
        }

        if (body is null)
        {
            return null;
        }

        IpcEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize(body, IpcJsonContext.Default.IpcEnvelope);
        }
        catch (JsonException ex)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, "The message is not a valid envelope.", ex);
        }

        if (envelope is null || string.IsNullOrEmpty(envelope.Type) || envelope.Version < 1)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, "The message envelope is incomplete.");
        }

        return new IpcMessage(envelope.Version, envelope.Type, envelope.Payload);
    }

    /// <exception cref="IpcProtocolException">The payload is missing or does not match <typeparamref name="T"/>.</exception>
    public static T ParsePayload<T>(IpcMessage message, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        if (message.Payload is not { ValueKind: JsonValueKind.Object } payload)
        {
            throw new IpcProtocolException(
                IpcProtocol.ErrorCodes.Malformed, $"The '{message.Type}' message has no payload object.");
        }

        try
        {
            return payload.Deserialize(typeInfo)
                ?? throw new IpcProtocolException(IpcProtocol.ErrorCodes.Malformed, $"The '{message.Type}' payload is null.");
        }
        catch (JsonException ex)
        {
            throw new IpcProtocolException(
                IpcProtocol.ErrorCodes.Malformed, $"The '{message.Type}' payload is invalid: {ex.Message}", ex);
        }
    }
}
