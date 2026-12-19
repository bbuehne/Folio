using Folio.Core.Ipc;

namespace Folio.Core.Mcp;

/// <summary>
/// What the MCP tools (<see cref="FolioMcpTools"/>) need from the running Folio (ADR 0710). The real implementation is
/// <see cref="PipeFolioDisplay"/> (the current-user pipe); tests use a fake. Arguments are already validated.
/// </summary>
/// <remarks>Errors: <see cref="FolioNotRunningException"/> when no Folio runs (only <see cref="OpenAsync"/> starts one),
/// <see cref="IpcRemoteErrorException"/> with a <see cref="DisplayProtocol.ErrorCodes"/> or <see cref="IpcProtocol.ErrorCodes"/>
/// code when Folio answered with an error, <see cref="DisplayUnavailableException"/> for a Folio too old to answer, and
/// <see cref="InstanceUnavailableException"/>, <see cref="TimeoutException"/> or <see cref="IpcException"/> when it could not be
/// reached.</remarks>
public interface IFolioDisplay
{
    /// <summary>Opens the file (starting Folio in the background first if it is not running) and waits for render-complete.</summary>
    Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken);

    Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken);

    Task CloseAsync(string path, CancellationToken cancellationToken);

    Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken);

    /// <summary>Captures a tab's visible page after the person allowed it for the session (ADR 0715 amendment). Does not start Folio.</summary>
    Task<DisplayScreenshot> ScreenshotAsync(DisplayScreenshotCommand command, CancellationToken cancellationToken);
}

/// <summary>No Folio is running for this user and data directory, and the command does not start one.</summary>
public sealed class FolioNotRunningException : IpcException
{
    public FolioNotRunningException()
        : base("Folio is not running, so no file is open in it. Use the open tool to start Folio and show a file.")
    {
    }

    public FolioNotRunningException(string message)
        : base(message)
    {
    }

    public FolioNotRunningException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
