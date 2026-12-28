using System.ComponentModel;
using System.Globalization;
using Folio.App.Maui.Views;
using Folio.Core.Preview;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// The rendered view of an HTML tab: a bar (Reload, the scripts switch, what the view has to say) over the isolated page. The
/// <see cref="HtmlPreviewSession"/> decides what is shown and when it loads again; this carries it out. Main thread.
/// </summary>
internal sealed class HtmlPane : RenderedPane, IHtmlViewPrinting, IShownPage
{
    private static readonly TimeSpan AnswerTime = TimeSpan.FromMilliseconds(700);

    private readonly DocumentTabViewModel _tab;
    private readonly HtmlPreviewSession _session;
    private readonly UserContentWeb _web;
    private readonly ICommandRegistry _commands;
    private readonly PageRecovery _recovery = new();
    private readonly HorizontalStackLayout _buttons = new() { Spacing = 8, VerticalOptions = LayoutOptions.Center };
    private readonly Label _message = new() { FontSize = 14, VerticalOptions = LayoutOptions.Center, AutomationId = "HtmlNotice" };
    private HtmlContentView? _view;
    private volatile UserPageLoad _page = new(0, false);
    private string? _address;
    private ScrollRead? _place;
    private int? _heading; // picked in the outline while the page was loading
    private long _turn;
    private long _requests;
    private bool _remoteBlocked;
    private bool _finished;
    private bool _shown;
    private bool _disposed;

    public HtmlPane(DocumentTabViewModel tab, EditorPages pages)
    {
        _tab = tab;
        _web = pages.UserWeb;
        _commands = pages.Commands;
        _session = new HtmlPreviewSession(tab, pages.Context, pages.Dispatcher, _web.Log);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
        var bar = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 12, Padding = new Thickness(8, 6) };
        bar.Add(_buttons, 0);
        bar.Add(_message, 1);
        this.Add(bar, 0, 0);
        FolioWindowPage.SetTextColor(_message);
        _session.StateChanged += OnStateChanged;
        _session.PropertyChanged += OnSessionChanged;
        _session.ZoomChanged += OnZoomChanged;
        _session.HeadingRevealRequested += OnHeadingRevealRequested;
        _tab.HtmlFindRequested += OnFindRequested;
        _requests = _session.UserRequests;
        _session.AttachPrintView(this);
        LoadState();
    }

    public override void Show()
    {
        _shown = true;
        if (_recovery.Shown()) LoadState();
    }

    public override void Hide()
    {
        if (_shown) _view?.Web?.FindInteraction?.DismissFindNavigator();
        _shown = false;
    }

    // ---- printing the page as it is (ADR 0849) ----

    IPrintablePage IHtmlViewPrinting.Page => this;

    WKWebView? IShownPage.Web => _view?.Web;

    public bool IsShowingPage => !_disposed && _shown && _view?.Web is not null;

    public long LoadedRevision => _finished ? _page.Revision : -1;

    public int RequestsInFlight => _view?.Requests?.InFlight ?? 0;

    public Task<string?> ReadPrintReadinessJsonAsync(CancellationToken cancellationToken) =>
        _finished && _view is { } view ? view.RunAsync(UserContentScripts.ReadPrintReadiness).WaitAsync(cancellationToken) : Task.FromResult<string?>(null);

    public Task<bool> SetPrintColorSchemeAsync(bool light, CancellationToken cancellationToken)
    {
        if (_view?.Web is not { } web) return Task.FromResult(false);
        web.OverrideUserInterfaceStyle = light ? UIUserInterfaceStyle.Light : UIUserInterfaceStyle.Unspecified;
        return Task.FromResult(true);
    }

    public async Task<Func<Task>> KeepPlaceAsync()
    {
        if (_view is not { } view) return () => Task.CompletedTask;
        long turn = _turn;
        Task<string?> read = view.RunAsync(UserContentScripts.ReadScroll);
        ScrollRead? place = await Task.WhenAny(read, Task.Delay(AnswerTime)).ConfigureAwait(true) == read ? UserContentScripts.ParseScroll(await read.ConfigureAwait(true)) : null;
        return async () =>
        {
            // A load since then keeps the place itself.
            if (place is not { } at || _disposed || turn != _turn || !_finished || _view != view) return;
            await Task.WhenAny(view.RunAsync(UserContentScripts.RestoreScroll(at.X, at.Y)), Task.Delay(AnswerTime)).ConfigureAwait(true);
        };
    }

    public override void TakeKeyboard() => _view?.Web?.BecomeFirstResponder();

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session.StateChanged -= OnStateChanged;
        _session.PropertyChanged -= OnSessionChanged;
        _session.ZoomChanged -= OnZoomChanged;
        _session.HeadingRevealRequested -= OnHeadingRevealRequested;
        _tab.HtmlFindRequested -= OnFindRequested;
        _session.AttachPrintView(null);
        _session.Dispose();
        EndView();
    }

    private void OnStateChanged(object? sender, HtmlViewState state)
    {
        if (state.Revision == _page.Revision) DrawBar();
        else LoadState();
    }

    /// <summary>Loads what the session says now. A page of the same document keeps the reader's place.</summary>
    private async void LoadState()
    {
        if (_disposed) return;
        if (_session.UserRequests != _requests)
        {
            _requests = _session.UserRequests;
            _recovery.TryAgain(_shown); // the user asked for the page again after it had stopped
        }

        HtmlViewState state = _session.State;
        long turn = ++_turn;
        string? address = state.DocumentUri is { } document ? UserContentWebKit.AddressOf(document) : null;
        if (address is null || !_recovery.MayLoad)
        {
            _page = new(state.Revision, false);
            _address = null;
            EndView();
            DrawBar();
            return;
        }

        if (address != _address)
        {
            _place = null;
            _heading = null;
        }
        else if (_finished && _view is { } old)
        {
            Task<string?> read = old.RunAsync(UserContentScripts.ReadScroll);
            bool answered = await Task.WhenAny(read, Task.Delay(AnswerTime)).ConfigureAwait(true) == read;
            if (_disposed || turn != _turn) return;
            if (answered) _place = UserContentScripts.ParseScroll(await read.ConfigureAwait(true)) ?? _place;
            else EndView(); // a script of the page never ends: a new page process is the only way on
        }

        _page = new(state.Revision, state.ScriptsEnabled && _web.ScriptsAllowed);
        _address = address;
        _finished = false;
        _remoteBlocked = false;
        if (_view is null)
        {
            _view = new HtmlContentView
            {
                UserWeb = _web,
                Session = _session,
                Page = () => _page,
                Used = () => _tab.NoteKeyboardPane(FindPane.Preview),
                PageStarted = OnStarted,
                PageLoaded = OnLoaded,
                RemoteBlocked = OnRemoteBlocked,
                ZoomIn = () => _ = _commands.ExecuteAsync(CommandIds.ViewZoomIn),
                ProcessEnded = OnProcessEnded,
                AutomationId = "HtmlView",
            };
            _view.HandlerChanged += (sender, _) =>
            {
                if (ReferenceEquals(sender, _view)) Go();
            };
            this.Add(_view, 0, 1); // loads when its web view exists
        }
        else
        {
            Go();
        }

        DrawBar();
    }

    private void Go()
    {
        if (_view?.Web is { } web && _address is { } address) web.LoadRequest(new NSUrlRequest(new NSUrl(address)));
    }

    private void EndView()
    {
        if (_view is not { } view) return;
        _view = null;
        _finished = false;
        Remove(view);
        view.Handler?.DisconnectHandler();
    }

    private async void OnLoaded()
    {
        if (_view is not { } view) return;
        _finished = true;
        ScrollRead? kept = _place;
        _place = null;
        if (_heading is { } heading)
        {
            _heading = null; // the outline's choice wins over the old place (ADR 0533)
            await view.RunAsync(UserContentScripts.RevealHeading(heading)).ConfigureAwait(true);
        }
        else if (kept is { } place)
        {
            await view.RunAsync(UserContentScripts.RestoreScroll(place.X, place.Y)).ConfigureAwait(true);
        }

        if (_page.Scripts) return; // the page's own refusals are reported one by one
        string? count = await view.RunAsync(UserContentScripts.CountRemote).ConfigureAwait(true);
        if (!_disposed && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int found) && found > 0) OnRemoteBlocked();
    }

    private void OnRemoteBlocked()
    {
        if (_disposed) return;
        if (_remoteBlocked) return; // every frame reports its first
        _remoteBlocked = true;
        _web.Log.LogInformation("HTML view: remote content is blocked");
        DrawBar();
    }

    private void OnProcessEnded()
    {
        if (_disposed) return;
        PageLossAction action = _recovery.PageLost(_shown);
        _web.Log.LogWarning("The web content process of an HTML view ended: {Action}", action);
        _finished = false;
        if (action == PageLossAction.Reload) Go();
        else if (action == PageLossAction.Stop) LoadState();
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(HtmlPreviewSession.Notice) or nameof(HtmlPreviewSession.ScriptsDisabled)) DrawBar();
    }

    private void OnZoomChanged(object? sender, double zoom)
    {
        _ = _view?.RunAsync(UserContentScripts.SetZoom(zoom));
    }

    /// <summary>The new page has begun: it gets the tab's zoom before most of it is drawn.</summary>
    private void OnStarted() => OnZoomChanged(this, _session.Zoom);

    private void OnHeadingRevealRequested(object? sender, int heading)
    {
        if (_finished && _view is { } view) _ = view.RunAsync(UserContentScripts.RevealHeading(heading));
        else _heading = heading;
    }

    /// <summary>The Mac's own find bar: it searches all frames and needs no script in the page.</summary>
    private void OnFindRequested(object? sender, HtmlFindEventArgs e)
    {
        if (!_shown || _view?.Web?.FindInteraction is not { } find) return;
        bool open = find.FindNavigatorVisible;
        if (open && e.Request is { Action: FindAction.FindNext, Query: null }) find.FindNext();
        else if (open && e.Request is { Action: FindAction.FindPrevious, Query: null }) find.FindPrevious();
        else
        {
            if (e.Request.Query is { Length: > 0 } query) find.SearchText = query;
            find.PresentFindNavigatorShowingReplace(false);
        }
    }

    private void DrawBar()
    {
        if (_disposed) return;
        HtmlViewState state = _session.State;
        _buttons.Clear();
        _buttons.Add(FolioWindowPage.MakeButton("Reload", () => _session.ReloadCommand.Execute(null)));
        if (_web.ScriptsAllowed)
        {
            _buttons.Add(FolioWindowPage.MakeButton(state.ScriptsEnabled ? "Turn Scripts Off" : "Turn Scripts On", () => _session.ToggleScriptsCommand.Execute(null)));
        }

        string?[] parts =
        [
            _recovery.IsStopped ? "This page stopped working several times in a short time. Reload tries again." : null,
            _session.Notice,
            state.ScriptsEnabled && !_web.ScriptsAllowed ? "Scripts are off: Folio cannot keep them from the network on this macOS." : null,
            _remoteBlocked ? "Content from the internet is not loaded. Folio for Mac always blocks it in HTML files." : null,
        ];
        _message.Text = string.Join("  ", parts.Where(p => p is { Length: > 0 }));
    }
}
