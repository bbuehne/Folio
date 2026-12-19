using Folio.Core.Ipc;

namespace Folio.Core.Mcp;

/// <summary>
/// <see cref="IFolioDisplay"/> over the current-user pipe (ADR 0710, 0711): each command is one <see cref="DisplayClient"/>
/// connection to the primary of <paramref name="identity"/>. Only <see cref="OpenAsync"/> starts a primary when none runs,
/// the way a first <c>--wait</c> launch does (ADR 0150): <paramref name="startPrimary"/> starts it in the background and this
/// connects to whichever primary wins the election. The other commands report <see cref="FolioNotRunningException"/> instead
/// of starting Folio just to say that nothing is open.
/// </summary>
/// <param name="startPrimary">Starts a background primary for the same identity (the shell's <c>--background-primary</c>
/// process). Never called when a primary already runs.</param>
/// <param name="options">Timeouts; null for the defaults.</param>
public sealed class PipeFolioDisplay(InstanceIdentity identity, Func<IStartedPrimary> startPrimary, SingleInstanceOptions? options = null) : IFolioDisplay
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly InstanceIdentity _identity = identity ?? throw new ArgumentNullException(nameof(identity));
    private readonly Func<IStartedPrimary> _startPrimary = startPrimary ?? throw new ArgumentNullException(nameof(startPrimary));
    private readonly SingleInstanceOptions _options = options ?? new SingleInstanceOptions();
    private readonly DisplayClient _client = new(identity.PipeName, ConnectTimeout, DisplayProtocol.CommandTimeout);

    public async Task<DisplayOpened> OpenAsync(DisplayOpenCommand command, CancellationToken cancellationToken)
    {
        // Connects to the running primary, or starts one and connects to it; the connection itself carries no request (the
        // primary sees a client that hung up after the handshake) and only proves a primary is serving the pipe.
        InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(_identity, _startPrimary, _options, cancellationToken).ConfigureAwait(false);
        await launch.DisposeAsync().ConfigureAwait(false);
        return await _client.OpenAsync(command, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<DisplayTab>> ListTabsAsync(CancellationToken cancellationToken) =>
        WhenRunningAsync(ct => _client.ListTabsAsync(ct), cancellationToken);

    public Task<DisplayRenderReport> RenderReportAsync(string path, TimeSpan timeout, CancellationToken cancellationToken) =>
        WhenRunningAsync(ct => _client.RenderReportAsync(path, timeout, ct), cancellationToken);

    public Task CloseAsync(string path, CancellationToken cancellationToken) =>
        WhenRunningAsync(
            async ct =>
            {
                await _client.CloseAsync(path, ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task<DisplayTab> RevealAsync(string path, int line, CancellationToken cancellationToken) =>
        WhenRunningAsync(ct => _client.RevealAsync(path, line, ct), cancellationToken);

    public Task<DisplayScreenshot> ScreenshotAsync(DisplayScreenshotCommand command, CancellationToken cancellationToken) =>
        WhenRunningAsync(ct => _client.ScreenshotAsync(command, ct), cancellationToken);

    private async Task<T> WhenRunningAsync<T>(Func<CancellationToken, Task<T>> command, CancellationToken cancellationToken)
    {
        // The mutex exists exactly while a primary runs (Windows removes it with the last handle, also after a crash).
        if (!PrimaryMutex.Exists(_identity.MutexName))
        {
            throw new FolioNotRunningException();
        }

        try
        {
            return await command(cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException) when (!PrimaryMutex.Exists(_identity.MutexName))
        {
            // It exited between the check and the connection.
            throw new FolioNotRunningException();
        }
    }
}
