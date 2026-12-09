using System.Text.Json;
using System.Text.Json.Serialization;

namespace Folio.Core.Ipc;

// Wire types of protocol v1 (IpcProtocol). Internal: the public API exposes OpenRequest and friends.
// Unknown JSON properties are ignored so a later minor addition does not break v1 readers;
// 'required' members are enforced by System.Text.Json and a missing one is a malformed message.

internal sealed class IpcEnvelope
{
    [JsonPropertyName("v")]
    public required int Version { get; init; }

    public required string Type { get; init; }

    public JsonElement? Payload { get; init; }
}

internal sealed class HelloPayload
{
    public required int MinVersion { get; init; }

    public required int MaxVersion { get; init; }

    public required int ClientProcessId { get; init; }
}

internal sealed class WelcomePayload
{
    public required int Version { get; init; }

    public required int ServerProcessId { get; init; }

    public required string[] Capabilities { get; init; }
}

internal sealed class OpenTargetPayload
{
    public required string Path { get; init; }

    public int? Line { get; init; }
}

internal sealed class OpenPayload
{
    public required string WorkingDirectory { get; init; }

    public required OpenTargetPayload[] Targets { get; init; }

    public bool NewWindow { get; init; }

    public bool Wait { get; init; }
}

internal sealed class OpenedPayload
{
    public required string RequestId { get; init; }
}

internal sealed class CompletedPayload
{
    public required string RequestId { get; init; }
}

internal sealed class ErrorPayload
{
    public required string Code { get; init; }

    public required string Message { get; init; }

    public int? SupportedMinVersion { get; init; }

    public int? SupportedMaxVersion { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    MaxDepth = 16)]
[JsonSerializable(typeof(IpcEnvelope))]
[JsonSerializable(typeof(HelloPayload))]
[JsonSerializable(typeof(WelcomePayload))]
[JsonSerializable(typeof(OpenPayload))]
[JsonSerializable(typeof(OpenedPayload))]
[JsonSerializable(typeof(CompletedPayload))]
[JsonSerializable(typeof(ErrorPayload))]
internal sealed partial class IpcJsonContext : JsonSerializerContext;
