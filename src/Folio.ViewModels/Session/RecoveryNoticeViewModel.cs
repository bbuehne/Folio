using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Diagnostics;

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
}

/// <summary>
/// The calm, non-modal notice after a crash (ADR 0800), shown under the menu of every main window: "Folio closed
/// unexpectedly. Your unsaved changes were restored." after a start that found the previous run's marker, or "The editor
/// stopped and was restarted" after a WebView2 process failure. Offers the crash report (or the log) in File Explorer
/// and Dismiss. Nothing here saves into a user's file: restored text stays unsaved until the user saves it.
/// </summary>
/// <remarks>UI thread only.</remarks>
public sealed partial class RecoveryNoticeViewModel : ObservableObject
{
    private readonly Func<string, bool> _reveal;
    private Func<Task>? _openWhatsNew;

    /// <param name="reveal">Shows a file in File Explorer (selected); false when the shell failed.</param>
    /// <param name="logsDirectory">The log folder, revealed when no crash report or log file of the previous run is known.</param>
    public RecoveryNoticeViewModel(Func<string, bool> reveal, string logsDirectory)
    {
        _reveal = reveal ?? throw new ArgumentNullException(nameof(reveal));
        ArgumentException.ThrowIfNullOrWhiteSpace(logsDirectory);
        LogsDirectory = logsDirectory;
        ShowDetailsCommand = new RelayCommand(ShowDetails, () => DetailsPath is not null || Kind == RecoveryNoticeKind.WhatsNew);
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

    /// <summary>Why revealing the file failed, or null.</summary>
    [ObservableProperty]
    public partial string? RevealError { get; private set; }

    /// <summary>True while a notice is shown.</summary>
    public bool IsNoticeVisible => Kind != RecoveryNoticeKind.Hidden;

    /// <summary>True when the details button is shown.</summary>
    public bool HasDetails => DetailsPath is not null || Kind == RecoveryNoticeKind.WhatsNew;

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
        if (Kind == RecoveryNoticeKind.UncleanExit)
        {
            return;
        }

        Message = "Part of the editor stopped unexpectedly and was restarted.";
        Detail = "Your text was not affected: it comes from Folio's own copy, including unsaved changes.";
        DetailsPath = logFile ?? LogsDirectory;
        DetailsLabel = "Show _log";
        RevealError = null;
        Kind = RecoveryNoticeKind.EditorRestarted;
        ShowDetailsCommand.NotifyCanExecuteChanged();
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

        _openWhatsNew = openNotes;
        Message = "What's new in Folio " + version;
        Detail = "Folio was updated. The release notes list what changed.";
        DetailsPath = null;
        DetailsLabel = "View _release notes";
        RevealError = null;
        Kind = RecoveryNoticeKind.WhatsNew;
        OnPropertyChanged(nameof(HasDetails));
        ShowDetailsCommand.NotifyCanExecuteChanged();
        return true;
    }

    private void ShowDetails()
    {
        if (Kind == RecoveryNoticeKind.WhatsNew)
        {
            // The notes open in a tab; the notice goes away because it has done its job (it shows once per version).
            Func<Task>? open = _openWhatsNew;
            Dismiss();
            if (open is not null)
            {
                _ = RunAsync(open);
            }

            return;
        }

        if (DetailsPath is { } path)
        {
            RevealError = _reveal(path) ? null : "File Explorer could not be opened. The file is " + path;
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
        _openWhatsNew = null;
        Kind = RecoveryNoticeKind.Hidden;
        RevealError = null;
    }
}
