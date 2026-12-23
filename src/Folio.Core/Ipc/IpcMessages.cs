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

// Automation commands (AutomationProtocol, ADR 0110).

internal sealed class AutomationOpenWindowPayload
{
    public required string[] Paths { get; init; }

    public string? ViewMode { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }
}

internal sealed class AutomationWindowOpenedPayload
{
    public required string WindowId { get; init; }

    public required int TabCount { get; init; }

    public string? ActiveViewMode { get; init; }
}

internal sealed class AutomationSetThemePayload
{
    public required string Theme { get; init; }
}

internal sealed class AutomationWindowPayload
{
    public required string WindowId { get; init; }
}

internal sealed class AutomationWaitRenderedPayload
{
    public required string WindowId { get; init; }

    public required int TimeoutMs { get; init; }
}

internal sealed class AutomationRenderedPayload
{
    public required string WindowId { get; init; }

    public required int SurfaceCount { get; init; }
}

internal sealed class AutomationCapturedPayload
{
    public required string Path { get; init; }

    public required int PixelWidth { get; init; }

    public required int PixelHeight { get; init; }

    public required bool Stable { get; init; }
}

internal sealed class AutomationDialogPayload
{
    public required int TimeoutMs { get; init; }
}

internal sealed class AutomationRunCommandPayload
{
    public required string WindowId { get; init; }

    public required string CommandId { get; init; }
}

internal sealed class AutomationShowToolTipPayload
{
    public required string WindowId { get; init; }

    public required string AutomationId { get; init; }

    public string? Name { get; init; }
}

internal sealed class AutomationCaptureOwnedPayload
{
    public required string WindowId { get; init; }

    public required string AutomationId { get; init; }

    public required int TimeoutMs { get; init; }
}

internal sealed class AutomationEmptyPayload;

// Display commands (DisplayProtocol, ADR 0711).

internal sealed class DisplayOpenPayload
{
    public required string Path { get; init; }

    public int? Line { get; init; }

    public string? ViewMode { get; init; }

    public required int TimeoutMs { get; init; }
}

internal sealed class DisplayPathPayload
{
    public required string Path { get; init; }
}

internal sealed class DisplayRenderReportPayload
{
    public required string Path { get; init; }

    public required int TimeoutMs { get; init; }
}

internal sealed class DisplayRevealPayload
{
    public required string Path { get; init; }

    public required int Line { get; init; }
}

internal sealed class DisplayTabPayload
{
    public string? Path { get; init; }

    public required string Title { get; init; }

    public required string WindowId { get; init; }

    public required int WindowNumber { get; init; }

    public required bool IsActive { get; init; }

    public required string ViewMode { get; init; }

    public required string[] AvailableViewModes { get; init; }

    public required string Format { get; init; }

    public required bool HasUnsavedChanges { get; init; }

    public required bool IsReadOnly { get; init; }

    /// <summary>Added by ADR 0872; not required, so a peer without it still works (then false).</summary>
    public bool UpdatesOnHold { get; init; }
}

internal sealed class DisplayOpenedPayload
{
    public required DisplayTabPayload Tab { get; init; }

    public required bool AlreadyOpen { get; init; }

    public required string RenderWait { get; init; }
}

internal sealed class DisplayTabsPayload
{
    public required DisplayTabPayload[] Tabs { get; init; }
}

internal sealed class RenderProblemPayload
{
    public required string Kind { get; init; }

    public int? Line { get; init; }

    public required string Message { get; init; }

    public string? Source { get; init; }
}

internal sealed class RenderReportBodyPayload
{
    public required string State { get; init; }

    public long? Version { get; init; }

    public required int BlockErrors { get; init; }

    public required int RemoteImagesBlocked { get; init; }

    public string? Notice { get; init; }

    public required RenderProblemPayload[] Problems { get; init; }

    public required int ProblemsOmitted { get; init; }

    public string? Note { get; init; }
}

internal sealed class DisplayReportPayload
{
    public required DisplayTabPayload Tab { get; init; }

    public required string RenderWait { get; init; }

    public required RenderReportBodyPayload Report { get; init; }
}

internal sealed class DisplayRevealedPayload
{
    public required DisplayTabPayload Tab { get; init; }
}

internal sealed class DisplayScreenshotPayload
{
    public string? Path { get; init; }

    public int? Window { get; init; }

    public string? ViewMode { get; init; }

    public required string Session { get; init; }

    public required string Client { get; init; }
}

internal sealed class DisplayScreenshotTakenPayload
{
    public required DisplayTabPayload Tab { get; init; }

    public required byte[] Png { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }

    public required int CapturedWidth { get; init; }

    public required int CapturedHeight { get; init; }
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
[JsonSerializable(typeof(AutomationOpenWindowPayload))]
[JsonSerializable(typeof(AutomationWindowOpenedPayload))]
[JsonSerializable(typeof(AutomationSetThemePayload))]
[JsonSerializable(typeof(AutomationWindowPayload))]
[JsonSerializable(typeof(AutomationWaitRenderedPayload))]
[JsonSerializable(typeof(AutomationRenderedPayload))]
[JsonSerializable(typeof(AutomationCapturedPayload))]
[JsonSerializable(typeof(AutomationDialogPayload))]
[JsonSerializable(typeof(AutomationRunCommandPayload))]
[JsonSerializable(typeof(AutomationShowToolTipPayload))]
[JsonSerializable(typeof(AutomationCaptureOwnedPayload))]
[JsonSerializable(typeof(AutomationEmptyPayload))]
[JsonSerializable(typeof(DisplayOpenPayload))]
[JsonSerializable(typeof(DisplayPathPayload))]
[JsonSerializable(typeof(DisplayRenderReportPayload))]
[JsonSerializable(typeof(DisplayRevealPayload))]
[JsonSerializable(typeof(DisplayOpenedPayload))]
[JsonSerializable(typeof(DisplayTabsPayload))]
[JsonSerializable(typeof(DisplayReportPayload))]
[JsonSerializable(typeof(DisplayRevealedPayload))]
[JsonSerializable(typeof(DisplayScreenshotPayload))]
[JsonSerializable(typeof(DisplayScreenshotTakenPayload))]
[JsonSerializable(typeof(OpenRequests.OpenRequestPayload))]
[JsonSerializable(typeof(OpenRequests.OpenRequestAnswerPayload))]
internal sealed partial class IpcJsonContext : JsonSerializerContext;
