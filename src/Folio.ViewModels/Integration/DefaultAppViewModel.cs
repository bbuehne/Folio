using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Integration;

/// <summary>What the "Make Folio the default" notice shows (ADR 0735).</summary>
public enum DefaultAppNoticeState
{
    /// <summary>No notice.</summary>
    Hidden,

    /// <summary>"Make Folio the default for Markdown files?" with Open Default apps, Not now and Don't ask again.</summary>
    Offer,

    /// <summary>Windows Settings was opened; Folio checks again when the user comes back (or on Check again).</summary>
    Waiting,

    /// <summary>The check found that Windows now opens Markdown files with Folio.</summary>
    Done,
}

/// <summary>
/// "Make Folio the default" (ADR 0735). Windows protects the user's default app; Folio never writes it. This model reads who
/// opens Markdown and HTML files (<see cref="DefaultApps.Check"/>, read only) and opens Windows' Default apps page for Folio,
/// where the user makes the choice. It backs three places:
/// <list type="bullet">
/// <item>a non-modal notice in the main windows, offered at most once per run (<see cref="OfferAtStart"/>), only while
/// Markdown files are associated (<c>fileAssociations.markdown</c>), Windows does not open <c>.md</c> with Folio and
/// <c>fileAssociations.askToMakeDefault</c> is on. "Not now" hides it for this run; "Don't ask again" turns the setting off;</item>
/// <item>a permanent button and status in Settings > File associations;</item>
/// <item>the same button in the Welcome window when associations are on.</item>
/// </list>
/// After Windows Settings was opened, the next activation of a Folio window (the user coming back) or Check again re-reads the
/// defaults and updates the notice and the status. Nothing here writes the registry.
/// </summary>
public sealed partial class DefaultAppViewModel : ObservableObject, IDisposable
{
    private readonly SettingsStore _store;
    private readonly IAssociationQuery _query;
    private readonly string? _exePath;
    private readonly IDefaultAppsLauncher _launcher;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private bool _offered;
    private bool _awaitingReturn;
    private bool _disposed;

    /// <param name="store">The live settings (the association toggles and <c>fileAssociations.askToMakeDefault</c>).</param>
    /// <param name="query">Reads the current defaults (read only).</param>
    /// <param name="exePath">This Folio's installed exe, or null; a default whose executable is this exe counts as Folio.</param>
    /// <param name="launcher">Opens Windows' Default apps page.</param>
    /// <param name="dispatcher">Marshals settings changes (which may arrive on a background thread) to the UI thread.</param>
    public DefaultAppViewModel(
        SettingsStore store,
        IAssociationQuery query,
        string? exePath,
        IDefaultAppsLauncher launcher,
        IUiDispatcher dispatcher,
        ILogger? log = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _query = query ?? throw new ArgumentNullException(nameof(query));
        _exePath = exePath;
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? NullLogger.Instance;
        OpenDefaultAppsCommand = new RelayCommand(OpenDefaultApps, () => HasAssociations && !_disposed);
        MakeDefaultCommand = new RelayCommand(MakeDefault, () => HasAssociations && !_disposed);
        CheckAgainCommand = new RelayCommand(Refresh);
        NotNowCommand = new RelayCommand(NotNow);
        DontAskAgainCommand = new RelayCommand(DontAskAgain);
        DismissCommand = new RelayCommand(Hide);
        Refresh();
        _store.Changed += OnSettingsChanged;
    }

    /// <summary>The notice's state; <see cref="DefaultAppNoticeState.Hidden"/> when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoticeVisible), nameof(NoticeMessage), nameof(NoticeDetail), nameof(IsOffer), nameof(IsWaiting))]
    public partial DefaultAppNoticeState NoticeState { get; private set; }

    /// <summary>Who opens Markdown files, as a sentence.</summary>
    [ObservableProperty]
    public partial string MarkdownStatus { get; private set; } = string.Empty;

    /// <summary>Who opens HTML files, as a sentence.</summary>
    [ObservableProperty]
    public partial string HtmlStatus { get; private set; } = string.Empty;

    /// <summary>True when Windows opens <c>.md</c> files with Folio.</summary>
    [ObservableProperty]
    public partial bool IsMarkdownDefault { get; private set; }

    /// <summary>True when Windows opens <c>.html</c> files with Folio.</summary>
    [ObservableProperty]
    public partial bool IsHtmlDefault { get; private set; }

    /// <summary>Why Windows Settings could not be opened, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoticeDetail))]
    public partial string? LaunchError { get; private set; }

    /// <summary>The last check of Markdown, or null before the first.</summary>
    public FileTypeDefault? Markdown { get; private set; }

    /// <summary>The last check of HTML, or null before the first.</summary>
    public FileTypeDefault? Html { get; private set; }

    /// <summary>True when Folio is registered for at least one type (so Windows can offer it as a default).</summary>
    public bool HasAssociations => _store.Current.FileAssociations.Markdown || _store.Current.FileAssociations.Html || _store.Current.FileAssociations.Latex || _store.Current.FileAssociations.Text;

    /// <summary>The hint under the Settings and Welcome button.</summary>
    public string ButtonHint => HasAssociations
        ? "Opens Windows Settings > Default apps on Folio. Windows asks you to choose; Folio never changes your default app by itself."
        : "Turn on Markdown, HTML, LaTeX or text files first: Windows offers only apps registered for a file type.";

    public bool IsNoticeVisible => NoticeState != DefaultAppNoticeState.Hidden;

    public bool IsOffer => NoticeState == DefaultAppNoticeState.Offer;

    public bool IsWaiting => NoticeState == DefaultAppNoticeState.Waiting;

    /// <summary>The notice's first line.</summary>
    public string NoticeMessage => NoticeState switch
    {
        DefaultAppNoticeState.Offer => "Make Folio the default for Markdown files?",
        DefaultAppNoticeState.Waiting => "Choose Folio in Windows Settings",
        DefaultAppNoticeState.Done => "Folio now opens Markdown files.",
        _ => string.Empty,
    };

    /// <summary>The notice's second line.</summary>
    public string NoticeDetail => LaunchError is { } error
        ? $"Windows Settings could not be opened ({error}). Open Settings > Apps > Default apps, find Folio and choose it for .md."
        : NoticeState switch
        {
            DefaultAppNoticeState.Offer => "Windows opens .md files with another app. Windows asks you to confirm the change in its Default apps settings; Folio cannot change it by itself.",
            DefaultAppNoticeState.Waiting => "In Default apps, set .md (and .markdown) to Folio. Folio checks again when you come back.",
            DefaultAppNoticeState.Done => MarkdownStatus,
            _ => string.Empty,
        };

    /// <summary>Opens Windows' Default apps page on Folio (Settings and Welcome button); re-checks when the user comes back.</summary>
    public IRelayCommand OpenDefaultAppsCommand { get; }

    /// <summary>The notice's "Open Default apps": as <see cref="OpenDefaultAppsCommand"/>, and the notice waits for the user.</summary>
    public IRelayCommand MakeDefaultCommand { get; }

    /// <summary>Reads the defaults again now.</summary>
    public IRelayCommand CheckAgainCommand { get; }

    /// <summary>Hides the notice for this run.</summary>
    public IRelayCommand NotNowCommand { get; }

    /// <summary>Hides the notice and turns <c>fileAssociations.askToMakeDefault</c> off.</summary>
    public IRelayCommand DontAskAgainCommand { get; }

    /// <summary>Hides the notice.</summary>
    public IRelayCommand DismissCommand { get; }

    /// <summary>
    /// The once-per-run offer (after the session's windows and the first-run Welcome): shows the notice when Markdown files
    /// are associated, Windows does not open <c>.md</c> with Folio and the user has not said "Don't ask again". Any later
    /// call does nothing.
    /// </summary>
    public bool OfferAtStart()
    {
        if (_offered || _disposed)
        {
            return false;
        }

        _offered = true;
        Refresh();
        FileAssociationSettings settings = _store.Current.FileAssociations;
        bool offer = settings.Markdown && settings.AskToMakeDefault && Markdown is { IsFolioForPrimary: false };
        _log.LogInformation(
            "Default app offer: {Offer} (markdown associated {Associated}, ask {Ask}, .md default {ProgId})",
            offer, settings.Markdown, settings.AskToMakeDefault, Markdown?.Extensions[0].ProgId);
        if (offer)
        {
            LaunchError = null;
            NoticeState = DefaultAppNoticeState.Offer;
        }

        return offer;
    }

    /// <summary>A Folio window was activated: after Windows Settings was opened, that is the user coming back, so check again.</summary>
    public void OnAppActivated()
    {
        if (_awaitingReturn && !_disposed)
        {
            Refresh();
        }
    }

    /// <summary>Reads who opens each type now and updates the status, and the notice when it waits for the user.</summary>
    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        IReadOnlyList<FileTypeDefault> all;
        try
        {
            all = DefaultApps.CheckAll(_query, _exePath);
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            _log.LogWarning(ex, "The default apps could not be read");
            return;
        }

        Markdown = all.Single(t => ReferenceEquals(t.Type, FileAssociations.Markdown));
        Html = all.Single(t => ReferenceEquals(t.Type, FileAssociations.Html));
        IsMarkdownDefault = Markdown.IsFolioForPrimary;
        IsHtmlDefault = Html.IsFolioForPrimary;
        MarkdownStatus = Describe(Markdown, "Markdown");
        HtmlStatus = Describe(Html, "HTML");
        OnPropertyChanged(nameof(NoticeDetail));

        if ((NoticeState is DefaultAppNoticeState.Offer or DefaultAppNoticeState.Waiting) && IsMarkdownDefault)
        {
            _awaitingReturn = false;
            NoticeState = DefaultAppNoticeState.Done;
        }
        else if (_awaitingReturn && (IsMarkdownDefault || !HasAssociations))
        {
            _awaitingReturn = false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _store.Changed -= OnSettingsChanged;
    }

    /// <summary>The status sentence for one type (pure; public for the tests).</summary>
    public static string Describe(FileTypeDefault type, string name)
    {
        ArgumentNullException.ThrowIfNull(type);
        IReadOnlyList<string> folio = type.FolioExtensions;
        if (type.IsFolioForAll)
        {
            return $"Windows opens {Join(folio)} files with Folio.";
        }

        if (folio.Count > 0)
        {
            IEnumerable<string> others = type.Extensions.Where(e => !e.IsFolio).Select(e => e.Extension);
            return $"Windows opens {Join(folio)} files with Folio, and {Join([.. others])} files with another app.";
        }

        return $"Windows opens {name} files ({Join([.. type.Extensions.Select(e => e.Extension)])}) with another app.";
    }

    private static string Join(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    private void OpenDefaultApps()
    {
        Uri page = DefaultApps.SettingsPageUri;
        string? error = _launcher.Open(page);
        LaunchError = error;
        if (error is null)
        {
            _awaitingReturn = true;
            _log.LogInformation("Opened {Page}", page);
        }
        else
        {
            _log.LogWarning("Could not open {Page}: {Error}", page, error);
        }
    }

    private void MakeDefault()
    {
        OpenDefaultApps();
        if (LaunchError is null)
        {
            NoticeState = DefaultAppNoticeState.Waiting;
        }
    }

    private void NotNow()
    {
        _log.LogInformation("Default app offer: not now");
        Hide();
    }

    private void DontAskAgain()
    {
        SettingsUpdateResult result = _store.Update(s => s with { FileAssociations = s.FileAssociations with { AskToMakeDefault = false } });
        if (!result.Success)
        {
            // The notice goes away anyway; the offer comes back next run because the setting could not be kept.
            _log.LogWarning("Default app offer: Don't ask again could not be saved: {Error}", result.Error);
        }

        Hide();
    }

    private void Hide()
    {
        LaunchError = null;
        NoticeState = DefaultAppNoticeState.Hidden;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.FileAssociations == e.NewSettings.FileAssociations)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            OnPropertyChanged(nameof(HasAssociations));
            OnPropertyChanged(nameof(ButtonHint));
            OpenDefaultAppsCommand.NotifyCanExecuteChanged();
            MakeDefaultCommand.NotifyCanExecuteChanged();
            if (!_store.Current.FileAssociations.Markdown && NoticeState == DefaultAppNoticeState.Offer)
            {
                Hide(); // nothing to offer once Markdown is no longer associated
            }

            Refresh();
        });
    }
}
