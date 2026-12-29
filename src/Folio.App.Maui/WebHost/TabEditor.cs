using System.ComponentModel;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using ViewMode = Folio.ViewModels.Documents.ViewMode;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// One tab's editor: its page, the bridge and the <see cref="BridgeSession"/> between the page and the tab. Core holds the text, so
/// the page can be thrown away and made again. An HTML or LaTeX file has its rendered view next to it (<see cref="RenderedPane"/>).
/// Main thread, except where the bridge calls in.
/// </summary>
internal sealed class TabEditor : IContentPolicyTarget, IAsyncDisposable
{
    private readonly EditorPages _pages;
    private readonly ILogger _log;
    private RenderedPane? _rendered;
    private FormatKind _renderedKind;
    private readonly IUiDispatcher _dispatcher;
    private readonly PageRecovery _recovery = new();
    private readonly CancellationTokenSource _lifetime = new();
    private volatile PreviewContentPolicy _policy = PreviewContentPolicy.None;
    private TaskCompletionSource _takesKeys = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _handingOver;
    private int _pagesLost;
    private bool _elsewhere; // the user went on to a view of the Mac's own
    private bool _shown;
    private bool _disposed;

    public TabEditor(DocumentTabViewModel tab, EditorPages pages)
    {
        Tab = tab;
        _pages = pages;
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
            Used = () =>
            {
                bool back = _elsewhere;
                _elsewhere = false;
                tab.NoteKeyboardPane(FindPane.Editor);
                if (back && ShowsVersion) TakeKeyboard(); // a click alone would not give the version's editor the focus
            },
            Log = _log,
            AutomationId = "Editor",
        };
        Panes.Add(View);
        Endpoint = new BridgeEndpoint(
            new WebKitBridgeTransport(pages.Dispatcher, () => View.Web),
            new BridgeEndpointOptions { HostBuildId = pages.BuildId, Diagnostics = Report });
        Endpoint.SetHelloHandler(Session.HelloAsync);
        Endpoint.HandshakeCompleted += OnHandshakeCompleted;
        Session.Attach(Endpoint, this);
        Session.OpenFailureChanged += (_, _) => FailureChanged?.Invoke(this);
        Session.DocumentOpened += (_, _) => _dispatcher.Post(HandOverKeys); // also when only a retry succeeded
        tab.PropertyChanged += OnTabChanged;
    }

    /// <summary>The page could not open the document, stopped, or works again (<see cref="BridgeSession.OpenFailure"/>).</summary>
    public event Action<TabEditor>? FailureChanged;

    public DocumentTabViewModel Tab { get; }

    public BridgeSession Session { get; }

    /// <summary>What the tab shows: the editor page, the rendered view of an HTML or LaTeX file, or both side by side.</summary>
    public Grid Panes { get; } = new() { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 1, IsVisible = false };

    private FolioPageView View { get; }

    /// <summary>The page shows a kept version or a comparison (ADR 0833, 0868), in place of the text and the preview.</summary>
    private bool ShowsVersion => Tab.IsHistoryViewOpen || Tab.IsDiffViewOpen;

    /// <summary>Higher is more recent (<see cref="EditorPages"/> keeps the most recent ones).</summary>
    public long LastShown { get; set; }

    private BridgeEndpoint Endpoint { get; }

    /// <summary>The user is not in a view of the Mac's own: the keyboard belongs in this tab while it is shown.</summary>
    public bool WantsKeyboard => !_elsewhere;

    public void Show(bool takeKeyboard)
    {
        _shown = true;
        Panes.IsVisible = Session.OpenFailure is null;
        Arrange();
        if (_recovery.Shown()) View.Load();
        if (takeKeyboard) TakeKeyboard();
        else LeaveKeyboard();
    }

    /// <summary>
    /// The keyboard goes to a view of the Mac's own. The page's text field lets go of the focus, so that a click into the text gives it the
    /// focus again: only then does WebKit pass on keys.
    /// </summary>
    public void LeaveKeyboard()
    {
        _elsewhere = true;
        View.Keys?.Release();
        View.Web?.EvaluateJavaScript("document.activeElement?.blur()", static (_, _) => { });
    }

    /// <summary>The cursor goes to the text, or to the rendered view when that is all there is.</summary>
    public void TakeKeyboard()
    {
        _elsewhere = false;
        if (!_shown || _disposed) return;
        if (!View.IsVisible)
        {
            _rendered?.TakeKeyboard();
            return;
        }

        // The reason stands in place of the page: nobody can see what they type. After a crash what was typed waits for "Try Again".
        if (Session.OpenFailure is not null)
        {
            View.Keys?.Release();
            return;
        }

        // A page that is still opening drops keys. In the rendered view nobody types.
        if (!_takesKeys.Task.IsCompleted && Tab.ViewMode != ViewMode.Rendered)
        {
            View.Keys?.Take();
            return;
        }

        // WebKit takes keys for a text field only from the moment it gets the focus while the page has the keyboard. In a page that had to
        // give the keyboard to a view of the Mac's own, the field still has the focus, and every key would be lost.
        if (!ShowsVersion)
        {
            View.Web?.EvaluateJavaScript("document.activeElement?.blur()", static (_, _) => { });
            View.Web?.BecomeFirstResponder();
            Session.FocusPageRegion(Tab.ViewMode == ViewMode.Rendered ? FocusRegion.Preview : FocusRegion.Editor);
            return;
        }

        // A kept version or a comparison took the focus when it opened, while the list of versions had the keyboard. Its editor hears that
        // it lost the focus only in a page that has the keyboard, and until it hears that, it does not take the focus again.
        View.Web?.BecomeFirstResponder();
        View.Web?.EvaluateJavaScript("document.activeElement?.blur()", (_, _) =>
        {
            if (_shown && !_elsewhere && !_disposed) Session.FocusPageRegion(FocusRegion.Editor);
        });
    }

    /// <summary>The part of this tab that <paramref name="holder"/>, the view with the keyboard, is in. The page itself has to say which of its parts.</summary>
    public FocusRegion? RegionOf(UIKit.UIView holder) =>
        Holds(_rendered, holder) ? FocusRegion.Preview : Holds(View, holder) ? FocusRegion.Editor : null;

    /// <summary>The page is shown and has its document.</summary>
    public bool IsPageLive => _shown && View.IsVisible && Session is { IsDocumentOpen: true, OpenFailure: null } && _takesKeys.Task.IsCompleted;

    /// <summary>Focus Next Region came to <paramref name="region"/> of this tab (ADR 0821). False when it cannot have the keyboard now.</summary>
    public bool Focus(FocusRegion region)
    {
        if (!_shown || _disposed) return false;
        if (region == FocusRegion.Preview && _rendered is { IsVisible: true } pane)
        {
            LeaveKeyboard();
            pane.TakeKeyboard();
            Tab.NoteKeyboardPane(FindPane.Preview);
            return true;
        }

        if (!IsPageLive || View.Web is not { } web) return false;
        _elsewhere = false;
        Tab.NoteKeyboardPane(FindPane.Editor);
        web.BecomeFirstResponder();
        // As in TakeKeyboard: a field that still has the focus would lose every key.
        web.EvaluateJavaScript("document.activeElement?.blur()", (_, _) =>
        {
            if (_shown && !_elsewhere && !_disposed) Session.FocusPageRegion(region);
        });
        return true;
    }

    private static bool Holds(View? view, UIKit.UIView holder) => view?.Handler?.PlatformView is UIKit.UIView native && holder.IsDescendantOfView(native);

    /// <summary>Enters what the user typed for this document before it was shown. In the rendered view nobody types.</summary>
    public async void TypeFirst(string text)
    {
        if (_disposed || Tab.ViewMode == ViewMode.Rendered) return;
        if (!_takesKeys.Task.IsCompleted)
        {
            View.Keys?.Prepend(text);
            return;
        }

        try
        {
            if (!await Session.TypeAsync(text, _lifetime.Token).ConfigureAwait(true)) _log.LogInformation("{Count} typed characters were not taken by the page", text.Length);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // Closed.
        }
    }

    /// <summary>The page became ready by itself: it does not take the keyboard from where the user is now.</summary>
    private void TakeKeyboardBack()
    {
        if (!_elsewhere) TakeKeyboard();
    }

    public void Hide()
    {
        _shown = false;
        View.Keys?.Release();
        Panes.IsVisible = false;
        _rendered?.Hide();
    }

    /// <summary>
    /// Raw shows the editor, Rendered the HTML or PDF view, Split both (ADR 0406). Every other format has its rendered view in the editor
    /// page. While the page shows a version or a comparison, it is shown alone.
    /// The rendered view is made when it is first shown, and goes when the document has another format.
    /// </summary>
    private void Arrange()
    {
        if (_disposed || !_shown) return;
        FormatKind kind = Tab.Format.Kind;
        if (_rendered is { } old && kind != _renderedKind)
        {
            _rendered = null;
            Panes.Remove(old);
            old.Dispose();
        }

        bool rendered = kind is FormatKind.Html or FormatKind.LaTeX && Tab.ViewMode != ViewMode.Raw && !ShowsVersion;
        if (rendered && _rendered is null)
        {
            _renderedKind = kind;
            _rendered = kind == FormatKind.Html ? new HtmlPane(Tab, _pages) : new PdfPane(Tab, _pages, tookKeyboard: LeaveKeyboard, toText: TakeKeyboard);
            Panes.Add(_rendered);
        }

        View.IsVisible = !rendered || Tab.ViewMode == ViewMode.Split;
        Grid.SetColumnSpan(View, rendered ? 1 : 2);
        if (_rendered is not { } pane) return;
        pane.IsVisible = rendered;
        Grid.SetColumn(pane, View.IsVisible ? 1 : 0);
        Grid.SetColumnSpan(pane, View.IsVisible ? 1 : 2);
        if (rendered) pane.Show();
        else pane.Hide();
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (null or nameof(DocumentTabViewModel.ViewMode) or nameof(DocumentTabViewModel.Format)
            or nameof(DocumentTabViewModel.IsHistoryViewOpen) or nameof(DocumentTabViewModel.IsDiffViewOpen))) return;
        Arrange();
        // What had the keyboard may be hidden now. Later, because the page has to hear of the new view first.
        if (_shown) _dispatcher.Post(TakeKeyboardBack);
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
        if (drain && View.Keys?.HasText == true && Session.OpenFailure is null) await Task.WhenAny(_takesKeys.Task, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(true);
        if (drain && !await Session.DrainAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true)) _log.LogWarning("An editor was closed before its page answered");
        await DisposeAsync().ConfigureAwait(true);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        // Before the first wait: the window may be gone after it, and a page that still changed its bar then would end Folio.
        Endpoint.HandshakeCompleted -= OnHandshakeCompleted;
        Tab.PropertyChanged -= OnTabChanged;
        _rendered?.Dispose();
        await _lifetime.CancelAsync().ConfigureAwait(true);
        Session.Dispose();
        await Endpoint.DisposeAsync().ConfigureAwait(true);
        (Panes.Parent as Layout)?.Remove(Panes);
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
            _dispatcher.Post(TakeKeyboardBack);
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

    /// <summary>
    /// The page has its document: it gets what was typed until now, and then the keyboard. <see cref="EarlyKeys"/> goes on taking keys while
    /// the page enters the ones before, so none is lost and the order stays.
    /// </summary>
    private async void HandOverKeys()
    {
        if (_handingOver || _takesKeys.Task.IsCompleted) return; // a later open of the same page
        _handingOver = true;
        int page = _pagesLost;
        try
        {
            while (!_disposed && View.Keys is { } keys)
            {
                if (keys.IsComposing)
                {
                    await Task.Delay(50, _lifetime.Token).ConfigureAwait(true);
                    continue;
                }

                string text = keys.TakeText();
                if (text.Length == 0) break;
                if (!await Session.TypeAsync(text, _lifetime.Token).ConfigureAwait(true)) _log.LogInformation("{Count} typed characters were not taken by the page", text.Length);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            return; // closed
        }

        if (_disposed) return;
        _handingOver = false;
        if (page != _pagesLost) return; // the page went meanwhile: the next one gets the rest
        _takesKeys.TrySetResult();
        TakeKeyboardBack();
        View.Keys?.End();
    }

    private async void OnProcessEnded()
    {
        if (_disposed) return;
        _pagesLost++;
        if (_takesKeys.Task.IsCompleted) _takesKeys = new(TaskCreationOptions.RunContinuationsAsynchronously); // the next page drops keys too, until it has the document
        PageLossAction action = _recovery.PageLost(_shown);
        _log.LogWarning("The web content process of an editor ended: {Action}", action);
        await Endpoint.NotePageGoneAsync().ConfigureAwait(true);
        if (_disposed) return;
        if (action == PageLossAction.Reload)
        {
            View.Load();
            TakeKeyboardBack();
        }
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
