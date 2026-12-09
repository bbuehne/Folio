using System.Text;
using System.Text.Json;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// Result of <see cref="EnvelopeCodec.Decode"/>. Either <see cref="Envelope"/> is set, or
/// <see cref="Error"/> is set; <see cref="ReplyTo"/> is set when the failed message was readable
/// enough to be a request that deserves an error response (ARCHITECTURE 6.2).
/// </summary>
public sealed record DecodeResult(Envelope? Envelope, BridgeError? Error, RequestIdentity? ReplyTo)
{
    public bool Success => Envelope is not null;
}

/// <summary>The id and type of a request, enough to address an error response.</summary>
public sealed record RequestIdentity(string Id, string Type);

/// <summary>
/// Serializes and validates envelopes (ARCHITECTURE 6.2, 6.5). Payload contents are checked
/// later, against the catalogue entry, by <see cref="BridgeEndpoint"/>.
/// </summary>
public static class EnvelopeCodec
{
    /// <summary>Longest accepted <c>type</c>.</summary>
    public const int MaxTypeLength = 128;

    public static string Serialize(Envelope envelope) =>
        JsonSerializer.Serialize(envelope, BridgeJsonContext.Default.Envelope);

    /// <summary>UTF-8 size of a serialized message, the unit of <c>maxMessageBytes</c>.</summary>
    public static int Utf8Length(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Encoding.UTF8.GetByteCount(json);
    }

    /// <summary>Parses and validates one envelope received from the peer.</summary>
    public static DecodeResult Decode(string json, int maxMessageBytes = (int)ProtocolConstants.MaxMessageBytes)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > maxMessageBytes || Utf8Length(json) > maxMessageBytes)
        {
            return Fail(ErrorCode.TooLarge, $"Message exceeds {maxMessageBytes} bytes; large payloads must be chunked.", json);
        }

        Envelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize(json, BridgeJsonContext.Default.Envelope);
        }
        catch (JsonException e)
        {
            return Fail(ErrorCode.BadRequest, $"Malformed envelope: {e.Message}", json);
        }

        if (envelope is null)
        {
            return Fail(ErrorCode.BadRequest, "Envelope is null.", json);
        }

        string? problem = Validate(envelope, out ErrorCode code);
        return problem is null
            ? new DecodeResult(envelope, null, null)
            : new DecodeResult(null, new BridgeError { Code = code, Message = problem }, ReplyIdentity(envelope));
    }

    /// <summary>Returns why <paramref name="envelope"/> breaks the envelope rules, or null.</summary>
    public static string? Validate(Envelope envelope, out ErrorCode code)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        code = ErrorCode.BadRequest;
        if (envelope.V != ProtocolConstants.ProtocolVersion)
        {
            code = ErrorCode.VersionMismatch;
            return $"Envelope version {envelope.V} is not supported; this side speaks {ProtocolConstants.ProtocolVersion}.";
        }

        if (!IsValidId(envelope.Id)) return "Envelope id is empty or too long.";
        if (envelope.Type.Length is 0 or > MaxTypeLength) return "Envelope type is empty or too long.";
        if (envelope.Payload is not null && envelope.Transfer is not null) return "Envelope has both payload and transfer.";

        switch (envelope.Kind)
        {
            case Kind.Request:
            case Kind.Event:
                if (envelope.CorrelationId is not null) return "Only responses carry a correlationId.";
                if (envelope.Error is not null) return "Only responses carry an error.";
                break;
            case Kind.Response:
                if (!IsValidId(envelope.CorrelationId)) return "Response has no valid correlationId.";
                if (envelope.Error is not null && (envelope.Payload is not null || envelope.Transfer is not null))
                {
                    return "Error response must not carry a payload.";
                }

                break;
        }

        return envelope.Transfer is { } transfer ? ValidateTransfer(transfer) : null;
    }

    private static string? ValidateTransfer(TransferRef transfer)
    {
        if (!IsValidId(transfer.TransferId)) return "Transfer id is empty or too long.";
        if (transfer.TotalLength is < 1 or > ProtocolConstants.MaxTransferChars) return "Transfer totalLength is out of range.";
        if (transfer.ChunkCount < 1 || transfer.ChunkCount > transfer.TotalLength) return "Transfer chunkCount is out of range.";
        if (transfer.Sha256.Length != 64 || !transfer.Sha256.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
        {
            return "Transfer sha256 must be 64 lowercase hex characters.";
        }

        return null;
    }

    internal static bool IsValidId(string? id) => id is { Length: > 0 and <= (int)ProtocolConstants.MaxIdLength };

    private static RequestIdentity? ReplyIdentity(Envelope envelope) =>
        envelope.Kind == Kind.Request && IsValidId(envelope.Id) && envelope.Type.Length is > 0 and <= MaxTypeLength
            ? new RequestIdentity(envelope.Id, envelope.Type)
            : null;

    private static DecodeResult Fail(ErrorCode code, string message, string json) =>
        new(null, new BridgeError { Code = code, Message = message }, PeekRequest(json));

    /// <summary>Best effort: reads <c>id</c>, <c>kind</c> and <c>type</c> of a message that failed to decode.</summary>
    private static RequestIdentity? PeekRequest(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("kind", out JsonElement kind) && kind.ValueKind == JsonValueKind.String &&
                   kind.ValueEquals("request") &&
                   root.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String &&
                   IsValidId(id.GetString()) &&
                   root.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String &&
                   type.GetString() is { Length: > 0 and <= MaxTypeLength } typeName
                ? new RequestIdentity(id.GetString()!, typeName)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
