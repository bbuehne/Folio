using System.Text.Json.Serialization.Metadata;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// One entry of the bridge message catalogue (generated into <see cref="BridgeMessages"/> from
/// protocol.ts). Carries the wire name, direction and the source-generated serializer metadata.
/// </summary>
public abstract class BridgeMessageType
{
    private protected BridgeMessageType(string name, Direction direction, Milestone milestone)
    {
        Name = name;
        Direction = direction;
        Milestone = milestone;
    }

    /// <summary>Wire name, for example <c>doc.open</c>.</summary>
    public string Name { get; }

    public Direction Direction { get; }

    public Milestone Milestone { get; }

    public abstract Kind Kind { get; }

    /// <summary>Metadata for the payload (request params or event data).</summary>
    public abstract JsonTypeInfo PayloadTypeInfo { get; }

    /// <summary>Metadata for the response result; null for events.</summary>
    public abstract JsonTypeInfo? ResultTypeInfo { get; }

    /// <summary>True if the host may receive this message from the page.</summary>
    public bool HostReceives => Direction is Direction.PageToHost or Direction.Both;

    /// <summary>True if the host may send this message to the page.</summary>
    public bool HostSends => Direction is Direction.HostToPage or Direction.Both;

    public override string ToString() => Name;
}

/// <summary>A request/response message type.</summary>
public sealed class BridgeRequestType<TPayload, TResult> : BridgeMessageType
{
    public BridgeRequestType(
        string name,
        Direction direction,
        Milestone milestone,
        TimeSpan timeout,
        JsonTypeInfo<TPayload> payload,
        JsonTypeInfo<TResult> result)
        : base(name, direction, milestone)
    {
        Timeout = timeout;
        Payload = payload;
        Result = result;
    }

    /// <summary>How long the sender waits for the response (catalogue <c>timeoutMs</c>).</summary>
    public TimeSpan Timeout { get; }

    public JsonTypeInfo<TPayload> Payload { get; }

    public JsonTypeInfo<TResult> Result { get; }

    public override Kind Kind => Kind.Request;

    public override JsonTypeInfo PayloadTypeInfo => Payload;

    public override JsonTypeInfo? ResultTypeInfo => Result;
}

/// <summary>A fire-and-forget event message type.</summary>
public sealed class BridgeEventType<TPayload> : BridgeMessageType
{
    public BridgeEventType(string name, Direction direction, Milestone milestone, JsonTypeInfo<TPayload> payload)
        : base(name, direction, milestone)
    {
        Payload = payload;
    }

    public JsonTypeInfo<TPayload> Payload { get; }

    public override Kind Kind => Kind.Event;

    public override JsonTypeInfo PayloadTypeInfo => Payload;

    public override JsonTypeInfo? ResultTypeInfo => null;
}
