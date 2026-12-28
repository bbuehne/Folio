using System.ComponentModel;
using Folio.App.Maui.Views;
using Folio.Core.Latex;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// The rendered view of a LaTeX tab (ADR 0203, 0894): the question before the first download, the state of the compile, the find bar, the PDF
/// and the list of problems. The <see cref="LatexPreviewSession"/> does the work; this shows it and passes clicks on. Main thread.
/// </summary>
internal sealed class PdfPane : RenderedPane
{
    private readonly DocumentTabViewModel _tab;
    private readonly LatexPreviewSession _session;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly Action _toText;
    private readonly PageRecovery _recovery = new();
    private readonly PdfContentView? _view;
    private readonly PdfFindBar _find;
    private readonly ActivityIndicator _busy = new() { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Center };
    private readonly Label _stale = TextOf("LatexStale");
    private readonly Label _state = TextOf("LatexState");
    private readonly ProgressBar _progress = new() { Margin = new Thickness(12, 0, 12, 8), AutomationId = "LatexDownloadProgress" };
    private readonly Label _sync = TextOf("LatexSyncStatus");
    private readonly Label _link = TextOf("LatexLinkNotice");
    private readonly Button _download;
    private readonly Button _notNow;
    private readonly Button _cancel;
    private readonly Button _build;
    private readonly VerticalStackLayout _stopped = new() { Spacing = 12, Padding = 24, IsVisible = false };
    private readonly Label _summary = TextOf("LatexProblemsSummary");
    private readonly ProblemList _problems;
    private bool _ready;
    private bool _shown;
    private bool _disposed;

    /// <param name="tab">A LaTeX document.</param>
    /// <param name="pages">What the web views of this Folio need.</param>
    /// <param name="tookKeyboard">The user went from the text to a control of this pane.</param>
    /// <param name="toText">The text gets the keyboard.</param>
    public PdfPane(DocumentTabViewModel tab, EditorPages pages, Action tookKeyboard, Action toText)
    {
        _tab = tab;
        _dispatcher = pages.Dispatcher;
        _log = pages.Log;
        _toText = toText;
        _session = new LatexPreviewSession(tab, pages.Context, pages.Dispatcher, pages.Log);
        _download = Act("Download", "Downloads the pinned Tectonic release once from GitHub and checks it before use.", () => _session.DownloadCommand.Execute(null));
        _notNow = Act("Not now", "Nothing is downloaded. The document stays in the Raw view.", () => _session.NotNowCommand.Execute(null));
        _cancel = Act("Cancel", "Stops the download. Nothing is installed.", () => _session.CancelDownloadCommand.Execute(null));
        _build = Act("Build", "Compile now. Saving the document or a file it reads also compiles it.", () => _session.BuildCommand.Execute(null));
        SemanticProperties.SetDescription(_cancel, "Cancel the Tectonic download");
        SemanticProperties.SetDescription(_build, "Build the PDF now");
        SemanticProperties.SetDescription(_busy, "Compiling");
        SemanticProperties.SetDescription(_progress, "Tectonic download progress");
        _stale.Text = "Stale PDF";
        _stale.FontAttributes = FontAttributes.Bold;
        _stale.Padding = new Thickness(6, 2);
        SetCaution(_stale);
        SetCaution(_link);

        _find = new PdfFindBar(_session.Find, () =>
        {
            _tab.NoteKeyboardPane(FindPane.Preview); // Find Next is for the PDF
            tookKeyboard();
        });
        _problems = new ProblemList { Session = _session, TookKeyboard = tookKeyboard, ToDocument = TakeKeyboard };

        var bar = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8, Padding = new Thickness(12, 6) };
        bar.Add(_busy, 0);
        bar.Add(_stale, 1);
        bar.Add(_state, 2);
        bar.Add(new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { _download, _notNow, _cancel, _build } }, 3);
        _sync.Padding = _link.Padding = new Thickness(12, 4, 12, 8);
        _summary.Padding = new Thickness(12, 6);
        _summary.FontAttributes = FontAttributes.Bold;
        SemanticProperties.SetHeadingLevel(_summary, SemanticHeadingLevel.Level2);

        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)];
        this.Add(new VerticalStackLayout { Children = { bar, _progress, _sync, _link } }, 0, 0);
        this.Add(_find, 0, 1);
        if (pages.UserWeb.ScriptsAllowed)
        {
            _view = new PdfContentView
            {
                UserWeb = pages.UserWeb,
                WebRoot = pages.WebRoot,
                Pdf = _session.GetPdfBytes,
                Received = OnReceived,
                LinkPressed = OnLinkPressed,
                Used = () => _tab.NoteKeyboardPane(FindPane.Preview),
                ZoomIn = () => _ = pages.Commands.ExecuteAsync(CommandIds.ViewZoomIn),
                ProcessEnded = OnProcessEnded,
                Log = _log,
                AutomationId = "PdfView",
            };
            this.Add(_view, 0, 2);
        }
        else
        {
            // The page would run pdf.js on a file that may be hostile, and this macOS does not keep it from the network.
            Say("Folio cannot show the PDF safely on this macOS. File > Export to PDF saves it.", null);
        }

        this.Add(_stopped, 0, 2);
        this.Add(_summary, 0, 3);
        this.Add(_problems, 0, 4);
        AutomationId = "PdfPane";

        _session.PropertyChanged += OnSessionChanged;
        _session.PdfChanged += OnPdfChanged;
        _session.RevealRequested += OnRevealRequested;
        _session.ZoomChanged += OnZoomChanged;
        _session.ThemeChanged += OnThemeChanged;
        _session.EditorFocusRequested += OnEditorFocusRequested;
        _session.Find.CommandRequested += OnFindCommand;
        if (_session.Engine is { } engine) engine.PropertyChanged += OnEngineChanged;
        Draw();
    }

    public override void Show()
    {
        _shown = true;
        if (_recovery.Shown()) LoadPage();
    }

    public override void Hide() => _shown = false;

    public override void TakeKeyboard() => _view?.TakeKeyboard();

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session.PropertyChanged -= OnSessionChanged;
        _session.PdfChanged -= OnPdfChanged;
        _session.RevealRequested -= OnRevealRequested;
        _session.ZoomChanged -= OnZoomChanged;
        _session.ThemeChanged -= OnThemeChanged;
        _session.EditorFocusRequested -= OnEditorFocusRequested;
        _session.Find.CommandRequested -= OnFindCommand;
        if (_session.Engine is { } engine) engine.PropertyChanged -= OnEngineChanged;
        _find.Dispose();
        _problems.Handler?.DisconnectHandler();
        _session.Dispose();
        _view?.Handler?.DisconnectHandler();
    }

    // ---- the page ----

    private void LoadPage()
    {
        _ready = false;
        _view?.Load();
    }

    private void OnReceived(PdfPageMessage message)
    {
        if (_disposed) return;
        if (message is not PdfPageReady)
        {
            _session.OnPageMessage(message);
            return;
        }

        // The page starts with nothing. What was asked for before it listened comes now.
        _ready = true;
        Send(_session.PdfChannelOpen());
        if (_session.LastReveal is { } reveal && reveal.Revision == _session.PdfState.Revision) OnRevealRequested(this, reveal);
    }

    private void Send(string json)
    {
        if (_ready && !_disposed) _view?.Send(json);
    }

    private void OnPdfChanged(object? sender, LatexPdfState state) => Send(_session.PdfChannelOpen());

    private void OnRevealRequested(object? sender, LatexPdfReveal reveal) => Send(PdfViewChannel.Reveal(reveal.Revision, reveal.Page, reveal.Boxes));

    private void OnZoomChanged(object? sender, double zoom) => Send(PdfViewChannel.Zoom(zoom));

    private void OnThemeChanged(object? sender, bool dark) => Send(PdfViewChannel.Theme(dark));

    private void OnEditorFocusRequested(object? sender, EventArgs e) => _toText();

    private async void OnLinkPressed(Uri target, bool byUser)
    {
        if (_disposed) return;
        try
        {
            await _session.FollowLinkAsync(target, byUser).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "PDF view: a link could not be followed");
        }
    }

    private void OnProcessEnded()
    {
        if (_disposed) return;
        _ready = false;
        PageLossAction action = _recovery.PageLost(_shown);
        _log.LogWarning("The web content process of a PDF view ended: {Action}", action);
        if (action == PageLossAction.Reload) LoadPage();
        else if (action == PageLossAction.Stop) Say("Folio stopped showing this PDF. Its page stopped working several times in a short time.", TryAgain);
    }

    private void TryAgain()
    {
        if (_disposed || !_recovery.TryAgain(_shown)) return;
        _stopped.IsVisible = false;
        _view!.IsVisible = true;
        LoadPage();
    }

    /// <summary>Text in place of the page.</summary>
    private void Say(string text, Action? again)
    {
        _stopped.Clear();
        Label label = TextOf("PdfStopped");
        label.Text = text;
        _stopped.Add(label);
        if (again is not null) _stopped.Add(FolioWindowPage.MakeButton("Try Again", again));
        _stopped.IsVisible = true;
        if (_view is not null) _view.IsVisible = false;
    }

    // ---- finding ----

    private void OnFindCommand(object? sender, HtmlFindCommand command)
    {
        if (command.Operation == HtmlFindOperation.FocusInput)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed && _shown) _find.TakeKeyboard();
            });
            return;
        }

        Send(PdfViewChannel.Find(
            command.Operation switch
            {
                HtmlFindOperation.Next => PdfFindOperation.Next,
                HtmlFindOperation.Previous => PdfFindOperation.Previous,
                HtmlFindOperation.Stop => PdfFindOperation.Stop,
                _ => PdfFindOperation.Start,
            },
            command.Query, command.MatchCase, command.WholeWord));
        if (command.Operation == HtmlFindOperation.Stop && !_session.Find.IsOpen && _find.HasKeyboard) TakeKeyboard();
    }

    // ---- the bars ----

    private void OnEngineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LatexEngineViewModel.ProgressFraction)) _progress.Progress = _session.Engine!.ProgressFraction;
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed) return;
        if (e.PropertyName == nameof(LatexPreviewSession.NoPdfNote) && _session.PdfState.Revision == 0) Send(_session.PdfChannelOpen()); // the page says why it is empty
        Draw();
        string? news = e.PropertyName switch
        {
            nameof(LatexPreviewSession.StatusText) when !_session.IsDownloadBarVisible => _session.StatusText, // not every megabyte
            nameof(LatexPreviewSession.SyncStatusText) => _session.SyncStatusText,
            nameof(LatexPreviewSession.LinkNotice) => _session.LinkNotice,
            nameof(LatexPreviewSession.DiagnosticsSummary) => _session.DiagnosticsSummary,
            _ => null,
        };
        if (_shown && news is { Length: > 0 } && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(news));
    }

    private void Draw()
    {
        _busy.IsVisible = _busy.IsRunning = _session.IsBuilding;
        _stale.IsVisible = _session.IsStale;
        _state.Text = _session.StatusText;
        _progress.IsVisible = _session.IsDownloadBarVisible;
        Set(_sync, _session.SyncStatusText);
        Set(_link, _session.LinkNotice);
        _download.IsVisible = _session.IsConsentBarVisible || _session.IsEngineFailed || _session.IsDeclined;
        _download.Text = _session.IsEngineFailed ? "Try again" : "Download";
        SemanticProperties.SetDescription(_download, _session.IsEngineFailed ? "Download the Tectonic engine again" : "Download the Tectonic engine");
        _notNow.IsVisible = _session.IsConsentBarVisible;
        _cancel.IsVisible = _session.IsDownloadBarVisible;
        _build.IsVisible = _session.IsStatusBarVisible;
        _build.IsEnabled = _session.Status is not (LatexViewStatus.NotSaved or LatexViewStatus.Unavailable);
        _summary.Text = _session.DiagnosticsSummary;
        _summary.IsVisible = _problems.IsVisible = _session.HasDiagnostics;
        _problems.HeightRequest = Math.Min(_session.Diagnostics.Count, ProblemList.MostRows) * ProblemList.RowHeight;

        static void Set(Label label, string? text)
        {
            label.Text = text;
            label.IsVisible = text is { Length: > 0 };
        }
    }

    private static Label TextOf(string id)
    {
        var label = new Label { FontSize = 14, LineBreakMode = LineBreakMode.WordWrap, VerticalOptions = LayoutOptions.Center, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static void SetCaution(Label label) => label.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));

    private static Button Act(string title, string tip, Action act)
    {
        Button button = FolioWindowPage.MakeButton(title, act);
        ToolTipProperties.SetText(button, tip);
        return button;
    }
}
