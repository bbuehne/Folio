using Folio.Core.Ipc;
using Folio.Core.SessionBridge;

namespace Folio.App.Wpf.SessionBridge;

/// <summary>
/// The primary's side of the <c>inbox</c> pipe capability (ADR 0840 decision 7, ADR 0844). Like <see cref="Display.DisplayHost"/>
/// it exists before the single-instance election, because the pipe server needs its <see cref="Endpoint"/>; a session's hello
/// waits until <see cref="Attach"/> hands it the app's Inbox. The <see cref="Gate"/> (the <c>connections.claudeSessions</c>
/// switch) is decided by the app once the settings are read; until then a hello waits too, so it is never accepted or refused
/// on a guess. Every pipe check (current user, owner, elevation) stays in the instance server, unchanged.
/// </summary>
internal sealed class InboxHostBridge : IInboxHost
{
    private readonly TaskCompletionSource<IInboxHost> _host = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public InboxHostBridge()
    {
        Endpoint = new InboxEndpoint(this, Gate);
    }

    /// <summary>The connector's switch at the pipe; the app sets it from the setting (ConnectionsViewModel).</summary>
    public InboxGate Gate { get; } = new();

    /// <summary>Pass as <see cref="InstanceServerOptions.Inbox"/>.</summary>
    public InboxEndpoint Endpoint { get; }

    /// <summary>Called once by the shell when the app's Inbox exists.</summary>
    public void Attach(IInboxHost inbox) => _host.TrySetResult(inbox ?? throw new ArgumentNullException(nameof(inbox)));

    public async Task<InboxAttachResult> AttachAsync(SessionHello hello, IInboxSessionPeer peer, CancellationToken cancellationToken)
    {
        IInboxHost host = await _host.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await host.AttachAsync(hello, peer, cancellationToken).ConfigureAwait(false);
    }
}
