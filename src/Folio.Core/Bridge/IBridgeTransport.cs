using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// Host-to-page half of the transport. <c>Folio.App.Wpf</c> implements it over
/// <c>CoreWebView2.PostWebMessageAsJson</c>, marshalling to the UI thread (ARCHITECTURE 6.1, 7).
/// The page-to-host half is <see cref="BridgeEndpoint.ReceiveAsync"/>, fed from
/// <c>WebMessageReceived</c> with <c>args.Source</c> and <c>args.WebMessageAsJson</c>.
/// </summary>
public interface IBridgeTransport
{
    /// <summary>Posts one serialized envelope to the page. Calls arrive in the order they must be delivered.</summary>
    ValueTask SendAsync(string json, CancellationToken cancellationToken);
}

public enum BridgeDiagnosticLevel
{
    Info,
    Warning,
    Error,

    /// <summary>A message from an unexpected origin; dropped without a reply (ARCHITECTURE 6.4).</summary>
    Security,
}

/// <summary>Something the endpoint logged instead of throwing (dropped messages, handler failures).</summary>
public sealed record BridgeDiagnostic(BridgeDiagnosticLevel Level, string Message, string? MessageType = null);

/// <summary>Settings of a <see cref="BridgeEndpoint"/>. Limits default to the protocol constants.</summary>
public sealed record BridgeEndpointOptions
{
    /// <summary>This build's id, sent in the <c>bridge.hello</c> result and compared with the page's.</summary>
    public required string HostBuildId { get; init; }

    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Receives dropped-message, security and handler-failure reports. Called on the endpoint's loop.</summary>
    public Action<BridgeDiagnostic>? Diagnostics { get; init; }

    public int MaxMessageBytes { get; init; } = (int)ProtocolConstants.MaxMessageBytes;

    public int ChunkChars { get; init; } = (int)ProtocolConstants.ChunkChars;

    public int MaxTransferChars { get; init; } = (int)ProtocolConstants.MaxTransferChars;

    public int MaxConcurrentTransfers { get; init; } = (int)ProtocolConstants.MaxConcurrentTransfers;

    public TimeSpan TransferIdleTimeout { get; init; } = TimeSpan.FromMilliseconds(ProtocolConstants.TransferIdleTimeoutMs);

    /// <summary>Message types the endpoint accepts. Defaults to the generated catalogue; tests add entries.</summary>
    public IReadOnlyDictionary<string, BridgeMessageType> Catalogue { get; init; } = BridgeMessages.All;

    /// <summary>Replaces every catalogue request timeout; tests use it. Null uses the catalogue.</summary>
    public TimeSpan? RequestTimeoutOverride { get; init; }
}
