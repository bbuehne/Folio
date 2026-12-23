using Folio.Core.Ipc;
using Folio.Core.OpenRequests;

namespace Folio.App.Wpf.OpenRequests;

/// <summary>
/// The running Folio's side of the <c>openRequests</c> pipe capability (ADR 0881). It exists before the single-instance election, because the
/// pipe server needs its <see cref="Endpoint"/>; until the app attaches, requests are refused as "not running".
/// </summary>
internal sealed class OpenRequestHostBridge : IOpenRequestHost
{
    private volatile IOpenRequestHost? _host;

    public OpenRequestHostBridge() => Endpoint = new OpenRequestEndpoint(this);

    /// <summary>Pass as <see cref="InstanceServerOptions.OpenRequests"/>.</summary>
    public OpenRequestEndpoint Endpoint { get; }

    /// <summary>Called once by the shell when the app can take requests.</summary>
    public void Attach(IOpenRequestHost host) => _host = host ?? throw new ArgumentNullException(nameof(host));

    public OpenFileRefusal? Admit(ProjectFileRequest request) => _host is { } host ? host.Admit(request) : OpenFileRefusal.NotRunning;

    public void Handle(ProjectFileRequest request) => _host?.Handle(request);
}
