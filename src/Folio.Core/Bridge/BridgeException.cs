using System.Text.Json;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// A bridge request failed with a protocol error: the peer answered with an error response, the
/// request timed out, or the response could not be read. Request handlers throw it to answer with
/// a specific <see cref="ErrorCode"/>; any other exception from a handler is answered as
/// <see cref="ErrorCode.Internal"/>.
/// </summary>
public sealed class BridgeException : Exception
{
    public BridgeException()
        : this(ErrorCode.Internal, "Bridge error.")
    {
    }

    public BridgeException(string message)
        : this(ErrorCode.Internal, message)
    {
    }

    public BridgeException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = ErrorCode.Internal;
    }

    public BridgeException(
        ErrorCode code,
        string message,
        bool? retryable = null,
        IReadOnlyDictionary<string, JsonElement>? details = null)
        : base(message)
    {
        Code = code;
        Retryable = retryable;
        Details = details;
    }

    public ErrorCode Code { get; }

    public bool? Retryable { get; }

    public IReadOnlyDictionary<string, JsonElement>? Details { get; }

    /// <summary>The wire form of this error.</summary>
    public BridgeError ToBridgeError() => new()
    {
        Code = Code,
        Message = Message,
        Retryable = Retryable,
        Details = Details,
    };

    /// <summary>Wraps an error response received from the peer.</summary>
    public static BridgeException FromBridgeError(BridgeError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new BridgeException(error.Code, error.Message, error.Retryable, error.Details);
    }

    /// <summary>
    /// The <c>doc.applyEdits</c> conflict reply (ADR 0014): the page's model is at
    /// <paramref name="currentVersion"/>, not at the request's <c>baseVersion</c>.
    /// </summary>
    public static BridgeException Conflict(long currentVersion, string message = "Model version differs from baseVersion.") =>
        new(ErrorCode.Conflict, message, retryable: true, new Dictionary<string, JsonElement>
        {
            ["currentVersion"] = JsonSerializer.SerializeToElement(currentVersion, BridgeJsonContext.Default.Int64),
        });

    /// <summary>Reads <c>details.currentVersion</c> of a <see cref="ErrorCode.Conflict"/> error.</summary>
    public bool TryGetCurrentVersion(out long currentVersion)
    {
        currentVersion = 0;
        return Code == ErrorCode.Conflict &&
               Details is not null &&
               Details.TryGetValue("currentVersion", out JsonElement value) &&
               value.ValueKind == JsonValueKind.Number &&
               value.TryGetInt64(out currentVersion);
    }
}
