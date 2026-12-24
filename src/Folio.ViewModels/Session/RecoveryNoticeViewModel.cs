using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core;
using Folio.Core.Diagnostics;
using Folio.ViewModels.ExternalChanges;

namespace Folio.ViewModels.Session;

/// <summary>Which recovery the notice describes (ADR 0800).</summary>
public enum RecoveryNoticeKind
{
    /// <summary>No notice.</summary>
    Hidden,

    /// <summary>The previous run of Folio ended unexpectedly; this start restored what the hot-exit store held.</summary>
    UncleanExit,

    /// <summary>An editor's WebView2 process stopped and the editor was rebuilt from Folio's own copy of the text.</summary>
    EditorRestarted,

    /// <summary>Folio was updated since the last start: "What's new in Folio {version}" (ADR 0822).</summary>
    WhatsNew,

    /// <summary>Hot exit could not write unsaved text to disk several times in a row (ADR 0855). Goes away when it works again.</summary>
    UnsavedTextNotProtected,

    /// <summary>The first run after Setup: what was installed, and that nothing in Windows changed (ADR 0731 amendment, folio-tdo).</summary>
    FirstRun,

    /// <summary>The change monitor cannot watch: open files and folders may be out of date (ADR 0340 amendment, folio-yzu.4).</summary>
    WatchingStopped,
}

/// <summary>
/// The calm, non-modal notice after a crash (ADR 0800), shown under the menu of every main window: "Folio closed
/// unexpectedly. Your unsaved changes were restored." after a start that found the previous run's marker, or "The editor
/// stopped and was restarted" after a WebView2 process failure, or unsaved text that hot exit cannot write to disk (ADR 0855). Offers the crash report (or the log) in File Explorer
/// and Dismiss. Nothing here saves into a user's file: restored text stays unsaved until the user saves it. The same bar
/// carries the one-time "What's new" after an update (ADR 0822) and the first-run notice after Setup (ADR 0731 amendment).
/// </summary>
/// <remarks>UI thread only.</remarks>
public sealed partial class RecoveryNoticeViewModel : ObservableObject
{
    private readonly Func<string, bool> _reveal;
    private Func<Task>? _open;
    private bool _protectionDismissed;
    private MonitorState _watching; // what the person has not yet dismissed

    /// <param name="reveal">Shows a file in File Explorer (selected); false when the shell failed.</param>
    /// <param name="logsDirectory">The log folder, revealed when no crash report or log file of the previous run is known.</param>
    public RecoveryNoticeViewModel(Func<string, bool> reveal, string logsDirectory)
    {
        _reveal = reveal ?? throw new ArgumentNullException(nameof(reveal));
        ArgumentException.ThrowIfNullOrWhiteSpace(logsDirectory);
        LogsDirectory = logsDirectory;
        ShowDetailsCommand = new RelayCommand(ShowDetails, () => HasDetails);
        DismissCommand = new RelayCommand(Dismiss);
    }

    /// <summary>The log folder.</summary>
    public string LogsDirectory { get; }

    /// <summary>What the notice shows; <see cref="RecoveryNoticeKind.Hidden"/> when nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoticeVisible))]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial RecoveryNoticeKind Kind { get; private set; }

    /// <summary>The first line.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>The second line.</summary>
    [ObservableProperty]
    public partial string Detail { get; private set; } = string.Empty;

    /// <summary>The file "Show crash report" / "Show log" reveals, or null when the button is hidden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial string? DetailsPath { get; private set; }

    /// <summary>The button text for <see cref="DetailsPath"/>.</summary>
    [ObservableProperty]
    public partial string DetailsLabel { get; private set; } = "Show _log";

    /// <summary>What the details button does, as its tooltip.</summary>
    [ObservableProperty]
    public partial string DetailsToolTip { get; private set; } = RevealToolTip;

    private static readonly string RevealToolTip = $"Shows the file in {SystemWords.FileManager}. It holds technical details only, never your text.";

    /// <summary>Why revealing the file failed, or null.</summary>
    [ObservableProperty]
    public partial string? RevealError { get; private set; }

    /// <summary>True while a notice is shown.</summary>
    public bool IsNoticeVisible => Kind != RecoveryNoticeKind.Hidden;

    /// <summary>True when the details button is shown.</summary>
    public bool HasDetails => DetailsPath is not null || Kind is RecoveryNoticeKind.WhatsNew or RecoveryNoticeKind.FirstRun;

    /// <summary>Reveals <see cref="DetailsPath"/> in File Explorer.</summary>
    public IRelayCommand ShowDetailsCommand { get; }

    /// <summary>Hides the notice.</summary>
    public IRelayCommand DismissCommand { get; }

    /// <summary>
    /// After a start that found the previous run's marker: says Folio closed unexpectedly and how many tabs with unsaved
    /// changes came back.
    /// </summary>
    /// <param name="previous">What the marker said.</param>
    /// <param name="dirtyTabsRestored">Tabs restored with unsaved text (<see cref="SessionRestoreReport.DirtyTabsRestored"/>).</param>
    public void ShowUncleanExit(UncleanExit previous, int dirtyTabsRestored)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentOutOfRangeException.ThrowIfNegative(dirtyTabsRestored);
        Message = dirtyTabsRestored > 0
            ? "Folio closed unexpectedly. Your unsaved changes were restored."
            : "Folio closed unexpectedly last time.";
        Detail = dirtyTabsRestored switch
        {
            0 => "Your open files were reopened. There were no unsaved changes to bring back.",
            1 => "1 tab has its unsaved changes back. They are not saved to the file until you save.",
            _ => string.Create(CultureInfo.InvariantCulture, $"{dirtyTabsRestored} tabs have their unsaved changes back. They are not saved to the files until you save."),
        };
        (DetailsPath, DetailsLabel) = previous.CrashReportPath is { } report
            ? (report, "Show _crash report")
            : (previous.LogFilePath ?? LogsDirectory, "Show _log");
        DetailsToolTip = RevealToolTip;
        _open = null;
        RevealError = null;
        Kind = RecoveryNoticeKind.UncleanExit;
        ShowDetailsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// After an editor's WebView2 process failed and the editor was rebuilt: says so, and that the text came from Folio's
    /// own copy. Does not replace an <see cref="RecoveryNoticeKind.UncleanExit"/> notice the user has not dismissed.
    /// </summary>
    /// <param name="logFile">This process's log file, or null for the log folder.</param>
    public void ShowEditorRestarted(string? logFile)
    {
        if (Kind is RecoveryNoticeKind.UncleanExit or RecoveryNoticeKind.UnsavedTextNotProtected)
        {
            return;
        }

        Message = "Part of the editor stopped unexpectedly and was restarted.";
        Detail = "Your text was not affected: it comes from Folio's own copy, including unsaved changes.";
        DetailsPath = logFile ?? LogsDirectory;
        DetailsLabel = "Show _log";
        DetailsToolTip = RevealToolTip;
        _open = null;
        RevealError = null;
        Kind = RecoveryNoticeKind.EditorRestarted;
        ShowDetailsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Hot exit keeps failing (ADR 0855): names the tabs whose unsaved text is only in memory. Replaces any other notice, because
    /// it is about work that can be lost now. Announced once per run of failures; dismissing it lasts until saving has worked again.
    /// </summary>
    /// <param name="titles">The tabs, in window order; not empty.</param>
    /// <param name="logFile">This process's log file, or null for the log folder.</param>
    public void ShowUnsavedTextNotProtected(IReadOnlyList<string> titles, string? logFile)
    {
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentOutOfRangeException.ThrowIfZero(titles.Count);
        if (_protectionDismissed)
        {
            return;
        }

        const int shown = 3;
        string names = string.Join(", ", titles.Take(shown).Select(t => $"\"{t}\""))
            + (titles.Count > shown ? string.Create(CultureInfo.InvariantCulture, $" and {titles.Count - shown} more") : string.Empty);
        Message = titles.Count == 1
            ? $"Unsaved text in {names} is not protected."
            : string.Create(CultureInfo.InvariantCulture, $"Unsaved text in {titles.Count} tabs is not protected.");
        Detail = $"Folio cannot write its safety copy to disk. If Folio or {SystemWords.SystemName} stops now, that text is lost"
            + (titles.Count == 1 ? ". Save the document. " : $": {names}. Save these documents. ")
            + "Folio keeps trying, and this message goes away when it works.";
        DetailsPath = logFile ?? LogsDirectory;
        DetailsLabel = "Show _log";
        DetailsToolTip = RevealToolTip;
        _open = null;
        RevealError = null;
        Kind = RecoveryNoticeKind.UnsavedTextNotProtected;
        ShowDetailsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The safety copy works again, or no unsaved text needs one: the notice goes, and a later run of failures is shown again.</summary>
    public void ClearUnsavedTextNotProtected()
    {
        _protectionDismissed = false;
        if (Kind == RecoveryNoticeKind.UnsavedTextNotProtected)
        {
            Dismiss();
            _protectionDismissed = false;
        }
    }

    /// <summary>
    /// After an update: "What's new in Folio {version}" with a button that opens the release notes in a read-only tab. Nothing
    /// takes focus: the person decides whether to look. Never replaces a crash or editor notice that is still showing (the
    /// notes stay reachable from Settings, Updates and about). Returns whether the notice was shown.
    /// </summary>
    /// <param name="version">The version now running.</param>
    /// <param name="openNotes">Opens the notes in a tab.</param>
    public bool ShowWhatsNew(string version, Func<Task> openNotes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(openNotes);
        if (IsNoticeVisible)
        {
            return false;
        }

        _open = openNotes;
        Message = "What's new in Folio " + version;
        Detail = "Folio was updated. The release notes list what changed.";
        DetailsPath = null;
        DetailsLabel = "View _release notes";
        DetailsToolTip = "Opens the release notes in a tab.";
        RevealError = null;
        Kind = RecoveryNoticeKind.WhatsNew;
        OnPropertyChanged(nameof(HasDetails));
        ShowDetailsCommand.NotifyCanExecuteChanged();
        return true;
    }

    /// <summary>
    /// The first run after Setup (ADR 0731 amendment, owner 2026-12-20): says in plain words that Folio was installed for this
    /// Windows account only, where, and that Setup changed no file associations and no PATH, with a button that opens Settings
    /// on the Windows integration page. Nothing takes focus. Never replaces a crash or editor notice that is still showing.
    /// Returns whether the notice was shown.
    /// </summary>
    /// <param name="install">What was installed (<see cref="Folio.Core.Integration.FirstRunWelcome.Describe"/>).</param>
    /// <param name="openIntegration">Opens Settings on the Windows integration page.</param>
    public bool ShowFirstRun(Folio.Core.Integration.WelcomeInstallInfo install, Func<Task> openIntegration)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(openIntegration);
        if (IsNoticeVisible)
        {
            return false;
        }

        _open = openIntegration;
        Message = "Folio is installed for your Windows account only.";
        Detail = FirstRunDetail(install);
        DetailsPath = null;
        DetailsLabel = "_Windows integration...";
        DetailsToolTip = "Opens Settings on the Windows integration page, where you can choose which files Folio opens and add folio to your PATH.";
        RevealError = null;
        Kind = RecoveryNoticeKind.FirstRun;
        OnPropertyChanged(nameof(HasDetails));
        ShowDetailsCommand.NotifyCanExecuteChanged();
        return true;
    }

    /// <summary>The first-run notice's second line: where, the Start menu shortcut, what did not change, where updates come from.</summary>
    public static string FirstRunDetail(Folio.Core.Integration.WelcomeInstallInfo install)
    {
        ArgumentNullException.ThrowIfNull(install);
        return $"Setup put it in {install.InstallRoot} and added the Start menu shortcut \"{install.StartMenuShortcut}\". "
            + "It did not change your file associations or your PATH: Windows integration in Settings does that, if you want it. "
            + $"Updates come from {install.UpdateSource.AbsoluteUri}.";
    }

    /// <summary>
    /// The change monitor stopped watching, or watches again (folio-yzu.4). Nothing takes focus. A crash notice still showing stays, and so
    /// does unsaved text that is not protected (ADR 0855), which matters more; this one follows when that is gone. Dismissing this one keeps it away until the state changes again; it goes by itself when
    /// watching works again.
    /// </summary>
    /// <param name="state">What the monitor does now.</param>
    public void SetWatchingStopped(MonitorState state)
    {
        _watching = state;
        if (state != MonitorState.Watching)
        {
            ShowWatchingStopped();
        }
        else if (Kind == RecoveryNoticeKind.WatchingStopped)
        {
            Hide();
        }
    }

    private void ShowWatchingStopped()
    {
        if (Kind is RecoveryNoticeKind.UncleanExit or RecoveryNoticeKind.EditorRestarted or RecoveryNoticeKind.UnsavedTextNotProtected)
        {
            return; // shown by Dismiss
        }

        Message = "Folio cannot see changes that other programs make to your files.";
        Detail = _watching == MonitorState.Ended
            ? "Open files and folders may be out of date. Restart Folio to watch them again. Your own changes are safe, and saving still checks the file first."
            : "Open files and folders may be out of date. Folio keeps trying and catches up when it works again. Your own changes are safe, and saving still checks the file first.";
        DetailsPath = LogsDirectory;
        DetailsLabel = "Show _log";
        DetailsToolTip = RevealToolTip;
        _open = null;
        RevealError = null;
        Kind = RecoveryNoticeKind.WatchingStopped;
        ShowDetailsCommand.NotifyCanExecuteChanged();
    }

    private void ShowDetails()
    {
        if (Kind is RecoveryNoticeKind.WhatsNew or RecoveryNoticeKind.FirstRun)
        {
            // The notes or Settings open; the notice goes away because it has done its job (it shows once).
            Func<Task>? open = _open;
            Dismiss();
            if (open is not null)
            {
                _ = RunAsync(open);
            }

            return;
        }

        if (DetailsPath is { } path)
        {
            RevealError = _reveal(path) ? null : $"{SystemWords.FileManager} could not be opened. The file is {path}";
        }
    }

    private static async Task RunAsync(Func<Task> open)
    {
        try
        {
            await open().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The opener reports its own failures to the person; a notice button must never fault the UI thread.
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private void Dismiss()
    {
        _protectionDismissed |= Kind == RecoveryNoticeKind.UnsavedTextNotProtected;
        if (Kind == RecoveryNoticeKind.WatchingStopped)
        {
            _watching = MonitorState.Watching; // seen
        }

        Hide();
        if (_watching != MonitorState.Watching)
        {
            ShowWatchingStopped(); // it waited behind the notice just dismissed
        }
    }

    private void Hide()
    {
        _open = null;
        Kind = RecoveryNoticeKind.Hidden;
        RevealError = null;
    }
}
