using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// One tab's editor: its page, the bridge and the <see cref="BridgeSession"/> between the page and the tab. Core holds the text, so
/// the page can be thrown away and made again. Main thread, except where the bridge calls in.
/// </summary>
internal sealed class TabEditor : IContentPolicyTarget, IAsyncDisposable
{
    private readonly ILogger _log;
    private readonly IUiDispatcher _dispatcher;
    private readonly PageRecovery _recovery = new();
    private readonly CancellationTokenSource _lifetime = new();
    private volatile PreviewContentPolicy _policy = PreviewContentPolicy.None;
    private bool _shown;
    private bool _disposed;

    public TabEditor(DocumentTabViewModel tab, EditorPages pages)
    {
        Tab = tab;
        _log = pages.Log;
        _dispatcher = pages.Dispatcher;
        Session = new BridgeSession(tab, pages.Context, pages.Commands, pages.Dialogs, pages.Dispatcher, _log);
        View = new FolioPageView
        {
            WebRoot = pages.WebRoot,
            StartAddress = AppPageAddress.Editor(pages.BuildId),
            NetworkBlock = pages.NetworkBlock,
            Private = pages.Private,
            Policy = () => _policy,
            Received = (source, json) => _ = Endpoint!.ReceiveAsync(source, json),
            ProcessEnded = OnProcessEnded,
            Log = _log,
            IsVisible = false,
            AutomationId = "Editor",
        };
        Endpoint = new BridgeEndpoint(
            new WebKitBridgeTransport(pages.Dispatcher, () => View.Web),
            new BridgeEndpointOptions { HostBuildId = pages.BuildId, Diagnostics = Report });
        Endpoint.SetHelloHandler(Session.HelloAsync);
        Endpoint.HandshakeCompleted += OnHandshakeCompleted;
        Session.Attach(Endpoint, this);
        Session.OpenFailureChanged += (_, _) => FailureChanged?.Invoke(this);
    }

    /// <summary>The page could not open the document, stopped, or works again (<see cref="BridgeSession.OpenFailure"/>).</summary>
    public event Action<TabEditor>? FailureChanged;

    public DocumentTabViewModel Tab { get; }

    public BridgeSession Session { get; }

    public FolioPageView View { get; }

    /// <summary>Higher is more recent (<see cref="EditorPages"/> keeps the most recent ones).</summary>
    public long LastShown { get; set; }

    private BridgeEndpoint Endpoint { get; }

    public void Show()
    {
        _shown = true;
        View.IsVisible = Session.OpenFailure is null;
        if (_recovery.Shown()) View.Load();
        TakeKeyboard();
    }

    /// <summary>The cursor goes to the text, or to the rendered view when that is all there is.</summary>
    private void TakeKeyboard()
    {
        if (!_shown || _disposed) return;
        View.Web?.BecomeFirstResponder();
        Session.FocusPageRegion(Tab.ViewMode == Folio.ViewModels.Documents.ViewMode.Rendered ? FocusRegion.Preview : FocusRegion.Editor);
    }

    public void Hide()
    {
        _shown = false;
        View.IsVisible = false;
    }

    public void TryAgain()
    {
        if (_disposed || !_recovery.TryAgain(_shown)) return;
        Session.NotifyPageRetried();
        View.Load();
    }

    public Task ApplyContentPolicyAsync(PreviewContentPolicy policy)
    {
        _policy = policy; // read for every picture request
        return Task.CompletedTask;
    }

    /// <summary>Hands Core the last edits of the page (with <paramref name="drain"/>), then ends the page.</summary>
    public async Task CloseAsync(bool drain)
    {
        if (_disposed) return;
        if (drain && !await Session.DrainAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true)) _log.LogWarning("An editor was closed before its page answered");
        await DisposeAsync().ConfigureAwait(true);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _lifetime.CancelAsync().ConfigureAwait(true);
        Endpoint.HandshakeCompleted -= OnHandshakeCompleted;
        Session.Dispose();
        await Endpoint.DisposeAsync().ConfigureAwait(true);
        (View.Parent as Layout)?.Remove(View);
        View.Handler?.DisconnectHandler();
        _lifetime.Dispose();
    }

    private async void OnHandshakeCompleted(object? sender, HelloPayload hello)
    {
        try
        {
            CancellationToken stop = _lifetime.Token;
            DocOpenPayload payload = await Session.CreateOpenPayloadAsync(stop).ConfigureAwait(false);
            DocOpenResult result = await Endpoint.RequestAsync(BridgeMessages.DocOpen, payload, stop).ConfigureAwait(false);
            Session.NotifyDocumentOpened(result.Version);
            _log.LogInformation("An editor page opened its document"); // tools/mac/check-start.sh waits for this line
            _dispatcher.Post(TakeKeyboard);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException || ex is BridgeException { Code: ErrorCode.Cancelled })
        {
            // Closed, or a newer page took over and opens the document itself.
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "The page could not open the document");
            Session.NotifyDocumentOpenFailed(ex);
        }
    }

    private async void OnProcessEnded()
    {
        if (_disposed) return;
        PageLossAction action = _recovery.PageLost(_shown);
        _log.LogWarning("The web content process of an editor ended: {Action}", action);
        await Endpoint.NotePageGoneAsync().ConfigureAwait(true);
        if (_disposed) return;
        if (action == PageLossAction.Reload) View.Load();
        else if (action == PageLossAction.Stop) Session.NotifyPageStopped("Its page stopped working several times in a short time.");
    }

    private void Report(BridgeDiagnostic diagnostic) => _log.Log(
        diagnostic.Level switch
        {
            BridgeDiagnosticLevel.Error => LogLevel.Error,
            BridgeDiagnosticLevel.Info => LogLevel.Debug,
            _ => LogLevel.Warning,
        },
        "Bridge: {Message} {Type}", diagnostic.Message, diagnostic.MessageType);
}
