using Folio.Core.CommandLine;

namespace Folio.Core.Ipc;

/// <summary>
/// Called by <see cref="InstanceServer"/> for every validated open request from a second launch.
/// Runs on a threadpool thread; the shell marshals to its UI thread itself. Returning (the task
/// completing) means "accepted": the client then gets its acknowledgement. Throwing sends the client
/// an <c>error rejected</c> (exit code 4). For <see cref="OpenRequest.Wait"/> requests the shell must later
/// call <see cref="WaitCompletion.Complete"/> when the documents it opened for this request are closed.
/// </summary>
public delegate Task OpenRequestHandler(OpenRequest request, CancellationToken cancellationToken);

/// <summary>An open request received from another Folio launch.</summary>
public sealed class OpenRequest
{
    internal OpenRequest(
        string requestId,
        int protocolVersion,
        int clientProcessId,
        string workingDirectory,
        IReadOnlyList<OpenTarget> targets,
        bool newWindow,
        bool wait,
        CancellationToken clientDisconnected)
    {
        RequestId = requestId;
        ProtocolVersion = protocolVersion;
        ClientProcessId = clientProcessId;
        WorkingDirectory = workingDirectory;
        Targets = targets;
        NewWindow = newWindow;
        Wait = wait;
        Completion = wait ? new WaitCompletion() : null;
        ClientDisconnected = clientDisconnected;
    }

    /// <summary>Unique id of this request (32 hex characters).</summary>
    public string RequestId { get; }

    /// <summary>Negotiated protocol version of the connection.</summary>
    public int ProtocolVersion { get; }

    /// <summary>Process id the client reported (informational; the shell may pass it to
    /// diagnostics). Not authenticated beyond the pipe being open to the current user only (<see cref="CurrentUserPipe"/>).</summary>
    public int ClientProcessId { get; }

    /// <summary>The client's working directory, fully qualified.</summary>
    public string WorkingDirectory { get; }

    /// <summary>Targets with fully qualified paths, in command-line order. May be empty: a bare
    /// <c>folio</c> launch asks the primary to come to the front.</summary>
    public IReadOnlyList<OpenTarget> Targets { get; }

    public bool NewWindow { get; }

    public bool Wait { get; }

    /// <summary>Non-null exactly when <see cref="Wait"/> is true. The shell completes it when every
    /// document it opened for this request has been closed.</summary>
    public WaitCompletion? Completion { get; }

    /// <summary>Cancelled when a waiting client goes away (killed, Ctrl+C) before completion, so the
    /// shell can stop tracking the request. Only monitored for <see cref="Wait"/> requests.</summary>
    public CancellationToken ClientDisconnected { get; }
}

/// <summary>The shell's handle to finish a <c>--wait</c> request.</summary>
public sealed class WaitCompletion
{
    private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal WaitCompletion()
    {
    }

    /// <summary>True once <see cref="Complete"/> was called.</summary>
    public bool IsCompleted => _completed.Task.IsCompleted;

    /// <summary>Completes when <see cref="Complete"/> is called.</summary>
    public Task Completed => _completed.Task;

    /// <summary>Signals that the documents were closed; the server then sends <c>completed</c> and the
    /// waiting client exits with 0. Safe to call more than once and from any thread.</summary>
    public void Complete() => _completed.TrySetResult();
}
