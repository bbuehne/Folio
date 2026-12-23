using System.Text.Json.Serialization;
using Folio.Core.Ipc;

namespace Folio.Core.OpenRequests;

/// <summary>
/// The <c>openRequests</c> capability of the instance pipe (ADR 0881), an additive extension of pipe protocol v1 like
/// <see cref="DisplayProtocol"/>: one <see cref="AskOpen"/> after <c>hello</c>/<c>welcome</c>, answered by <see cref="Answered"/>.
/// </summary>
public static class OpenRequestProtocol
{
    /// <summary>Capability announced in <c>welcome</c>. Announced whether or not the person switched the feature on.</summary>
    public const string Capability = "openRequests";

    /// <summary><c>{client, project, path, line?}</c>.</summary>
    public const string AskOpen = "fileAskOpen";

    /// <summary><c>{code?}</c>: without a code, Folio took the request.</summary>
    public const string Answered = "fileAskAnswered";
}

internal sealed record OpenRequestPayload
{
    [JsonRequired]
    public required string Client { get; init; }

    [JsonRequired]
    public required string Project { get; init; }

    [JsonRequired]
    public required string Path { get; init; }

    public int? Line { get; init; }
}

internal sealed record OpenRequestAnswerPayload
{
    public string? Code { get; init; }
}

/// <summary>The running Folio's side of a request. Called on a threadpool thread.</summary>
public interface IOpenRequestHost
{
    /// <summary>Takes the request, or says why not. Decides from the switch and the time only: it must not look at the disk, or the answer
    /// and its delay would tell the caller about files.</summary>
    OpenFileRefusal? Admit(ProjectFileRequest request);

    /// <summary>Handles a request that <see cref="Admit"/> took. Called once for each, after the answer went out (also when the caller was
    /// gone by then). Returns at once; must not throw.</summary>
    void Handle(ProjectFileRequest request);
}

/// <summary>Answers open requests on the instance pipe: pass it as <see cref="InstanceServerOptions.OpenRequests"/>.</summary>
public sealed class OpenRequestEndpoint(IOpenRequestHost host)
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);
    private readonly IOpenRequestHost _host = host ?? throw new ArgumentNullException(nameof(host));

    internal async Task HandleAsync(IpcChannel channel, IpcMessage message)
    {
        OpenRequestPayload payload = IpcChannel.ParsePayload(message, IpcJsonContext.Default.OpenRequestPayload);
        ProjectFileRequest? request = OpenFileRequestFormat.TryCreate(payload.Client, payload.Project, payload.Path, payload.Line);
        OpenFileRefusal? refusal = request is null ? OpenFileRefusal.Invalid : _host.Admit(request);
        try
        {
            using var timeout = new CancellationTokenSource(ReplyTimeout);
            await channel.SendAsync(
                OpenRequestProtocol.Answered,
                new OpenRequestAnswerPayload { Code = refusal is { } reason ? OpenFileRequestFormat.CodeOf(reason) : null },
                IpcJsonContext.Default.OpenRequestAnswerPayload,
                timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            if (refusal is null)
            {
                _host.Handle(request!);
            }
        }
    }
}
