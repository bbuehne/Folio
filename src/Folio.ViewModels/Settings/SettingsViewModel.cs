using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.IO;
using Folio.Core.Settings;
using ChangeMarksMode = Folio.Core.Bridge.Protocol.ChangeMarksMode;
using WatchMode = Folio.Core.Changes.WatchMode;
using Folio.ViewModels.Display;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>One entry of a choice list: the value and its label.</summary>
public sealed record SettingsChoice<T>(T Value, string Label)
{
    /// <summary>The label, so lists and screen readers show text rather than the record's fields.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// The settings window's model (ADR 0160 to 0164). It edits the same <c>settings.json</c> that Core owns, through
/// <see cref="SettingsStore.Update"/>, and changes apply immediately: there is no OK, Cancel or Apply (a toggle writes the
/// one key it changed and the app reacts to the store's change event like it does for a hand edit of the file).
/// <para>
/// Mapping: every control reads its value from the last settings snapshot taken from the store and writes through a
/// function that changes one key. Numeric fields are text so partial typing is allowed; a value outside the documented
/// range shows its message next to the field and is not written (the store would refuse it too). Edits to the file made
/// elsewhere (an agent, the user) refresh the window; a field the user is half way through typing is left alone unless
/// the file changed that key.
/// </para>
/// <para>
/// A settings file that cannot be used (invalid JSON, unreadable) is never overwritten (ADR 0052): the controls are
/// disabled, the diagnostics are shown, and the user can fix the file (Open settings.json) or reset it, which first moves
/// the broken file aside to a backup next to it.
/// </para>
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;
    private const double BytesPerMib = 1024 * 1024;

    private readonly SettingsStore _store;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly Func<string, Task>? _openFile;
    private readonly DisplayScale? _display;
    private readonly Dictionary<string, NumericField> _numeric;
    private readonly AsyncRelayCommand _openFileCommand;
    private readonly AsyncRelayCommand _resetFileCommand;
    private readonly SettingsWindowServices _services;
    private FolioSettings _shown;
    private IReadOnlyList<string> _diagnosticLines = [];
    private bool _hasBlockingProblem;
    private string? _saveError;
    private bool _disposed;

    /// <summary>Creates the model over <paramref name="store"/>, shows its current values and follows its changes.</summary>
    /// <param name="store">The live settings store.</param>
    /// <param name="dispatcher">Marshals store events (which may arrive on a background thread) to the UI thread.</param>
    /// <param name="dialogs">Used to confirm resetting a broken settings file.</param>
    /// <param name="openFile">Opens a path for editing (the app opens it in a tab); null disables "Open settings.json".</param>
    /// <param name="display">The effective interface scale and the Windows text size, for the Accessibility section's summary
    /// (ADR 0734); null shows the setting alone.</param>
    /// <param name="defaultApp">"Make Folio the default" (ADR 0735) for the Windows integration page; null hides it (dev and test builds).</param>
    /// <param name="services">Version, updates, the Command Palette, the stylesheet and File Explorer (ADR 0808); null for none.</param>
    public SettingsViewModel(SettingsStore store, IUiDispatcher dispatcher, IDialogService dialogs, Func<string, Task>? openFile = null, DisplayScale? display = null, Integration.DefaultAppViewModel? defaultApp = null, SettingsWindowServices? services = null)
    {
        DefaultApp = defaultApp;
        _services = services ?? new SettingsWindowServices();
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _openFile = openFile;
        _display = display;
        _shown = store.Current;

        _numeric = new Dictionary<string, NumericField>
        {
            [nameof(FontSizeText)] = new(
                s => s.Editor.FontSize.ToString(Culture),
                text => ParseInt(text, EditorSettings.MinFontSize, EditorSettings.MaxFontSize, "Font size", "points",
                    v => s => s with { Editor = s.Editor with { FontSize = v } })),
            [nameof(ZoomPercentText)] = new(
                s => FormatNumber(s.Editor.Zoom * 100) + "%",
                text => ParseDouble(StripPercent(text), EditorSettings.MinZoom * 100, EditorSettings.MaxZoom * 100, "Document zoom", "percent",
                    v => s => s with { Editor = s.Editor with { Zoom = Math.Round(v / 100, 4) } })),
            [nameof(AutosaveDelayText)] = new(
                s => FormatNumber(s.Autosave.DelayMs / 1000.0),
                text => ParseDouble(text, AutosaveSettings.MinDelayMs / 1000.0, AutosaveSettings.MaxDelayMs / 1000.0, "Autosave delay", "seconds",
                    v => s => s with { Autosave = s.Autosave with { DelayMs = (int)Math.Round(v * 1000, MidpointRounding.AwayFromZero) } })),
            [nameof(PrintMarginMmText)] = new(
                s => s.Print.MarginMm.ToString(Culture),
                text => ParseInt(text, PrintSettings.MinMarginMm, PrintSettings.MaxMarginMm, "Print margin", "millimetres",
                    v => s => s with { Print = s.Print with { MarginMm = v } })),
            [nameof(PreviewThresholdMibText)] = new(
                s => FormatNumber(s.LargeFile.PreviewThresholdBytes / BytesPerMib),
                ParseThreshold),
            [nameof(HistoryMaxAgeDaysText)] = new(
                s => s.History.MaxAgeDays.ToString(Culture),
                text => ParseInt(text, HistorySettings.MinMaxAgeDays, HistorySettings.MaxMaxAgeDays, "History age", "days",
                    v => s => s with { History = s.History with { MaxAgeDays = v } })) { CommitsOnLeave = true },
            [nameof(HistoryMaxVersionsText)] = new(
                s => s.History.MaxVersionsPerFile.ToString(Culture),
                text => ParseInt(text, HistorySettings.MinMaxVersionsPerFile, HistorySettings.MaxMaxVersionsPerFile, "Versions per file", "versions",
                    v => s => s with { History = s.History with { MaxVersionsPerFile = v } })) { CommitsOnLeave = true },
            [nameof(HistoryMaxTotalMibText)] = new(
                s => FormatNumber(s.History.MaxTotalBytes / BytesPerMib),
                ParseHistoryTotal) { CommitsOnLeave = true },
        };

        _openFileCommand = new AsyncRelayCommand(OpenSettingsFileAsync, () => _openFile is not null && !_disposed);
        CommitHistoryLimitsCommand = new RelayCommand(CommitEditedNumbers);
        _resetFileCommand = new AsyncRelayCommand(ResetSettingsFileAsync, () => _hasBlockingProblem && !_disposed);

        foreach (NumericField field in _numeric.Values)
        {
            field.Text = field.Format(_shown);
        }

        RefreshDiagnostics();
        InitializeHistory();
        InitializeHistoryExclusions();
        InitializeExcludedFolders();
        InitializeLinkSites();
        InitializeOpenRequests();
        InitializeEponine();
        InitializeConnections();
        InitializeShortcuts();
        InitializeNavigation();
        _store.Changed += OnStoreChanged;
        _store.DiagnosticsChanged += OnStoreDiagnosticsChanged;
        if (_display is not null)
        {
            _display.Changed += OnDisplayChanged;
        }
    }

    /// <summary>"Make Folio the default" (ADR 0735), or null where Folio is not installed (the section's button is hidden).</summary>
    public Integration.DefaultAppViewModel? DefaultApp { get; }

    /// <summary>The setting behind the notice's "Don't ask again" (<c>fileAssociations.askToMakeDefault</c>, ADR 0735).</summary>
    public bool AskToMakeDefault
    {
        get => _shown.FileAssociations.AskToMakeDefault;
        set => Commit(_shown.FileAssociations.AskToMakeDefault == value, s => s with { FileAssociations = s.FileAssociations with { AskToMakeDefault = value } }, nameof(AskToMakeDefault));
    }

    private bool IsMac => _services.Platform == Commands.ShortcutPlatform.Mac;

    /// <summary>Raised once when the model is disposed (the window closed).</summary>
    public event EventHandler? Disposed;

    /// <summary>The choices for <see cref="Theme"/>.</summary>
    public IReadOnlyList<SettingsChoice<ThemeMode>> ThemeChoices => SettingsCatalog.ThemeChoices;

    /// <summary>The choices for <see cref="DefaultViewMode"/> (ADR 0733).</summary>
    public IReadOnlyList<SettingsChoice<DefaultViewMode>> DefaultViewModeChoices => SettingsCatalog.DefaultViewModeChoices;

    /// <summary>The choices for <see cref="WatchModeDefault"/> (ADR 0838).</summary>
    public IReadOnlyList<SettingsChoice<WatchMode>> WatchModeChoices => SettingsCatalog.WatchModeChoices;

    /// <summary>The choices for <see cref="ChangeMarks"/> (ADR 0834).</summary>
    public IReadOnlyList<SettingsChoice<ChangeMarksMode>> ChangeMarksChoices => SettingsCatalog.ChangeMarksChoices;

    /// <summary>What each of <see cref="ChangeMarksChoices"/> does (shown under its card).</summary>
    public string ChangeMarksExplanation => SettingsCatalog.ChangeMarksExplanation;

    /// <summary>The choices for <see cref="PrintPageSize"/> (ADR 0610).</summary>
    public IReadOnlyList<SettingsChoice<PrintPageSize>> PrintPageSizeChoices => SettingsCatalog.PrintPageSizeChoices;

    /// <summary>The choices for <see cref="PrintOrientation"/>.</summary>
    public IReadOnlyList<SettingsChoice<PrintOrientation>> PrintOrientationChoices => SettingsCatalog.PrintOrientationChoices;

    /// <summary>The choices for <see cref="PrintTheme"/>.</summary>
    public IReadOnlyList<SettingsChoice<PrintTheme>> PrintThemeChoices => SettingsCatalog.PrintThemeChoices;

    /// <summary>The Document zoom steps Ctrl+= and Ctrl+- move through (<see cref="ZoomLevels.Steps"/>), as the editable list offers them.</summary>
    public IReadOnlyList<string> ZoomChoices { get; } = [.. ZoomLevels.Steps.Select(ZoomLevels.Percent)];

    /// <summary>Full path of the settings file.</summary>
    public string SettingsFilePath => _store.FilePath;

    /// <summary>False when the settings file cannot be used: the controls are disabled until it is fixed or reset.</summary>
    public bool IsEditable => !_hasBlockingProblem;

    /// <summary>True when the settings file has a problem that stops editing here.</summary>
    public bool HasBlockingProblem => _hasBlockingProblem;

    /// <summary>One line per diagnostic from the store (warnings about single keys, or why the file is unusable).</summary>
    public IReadOnlyList<string> DiagnosticLines => _diagnosticLines;

    /// <summary>True when <see cref="DiagnosticLines"/> is not empty.</summary>
    public bool HasDiagnostics => _diagnosticLines.Count > 0;

    /// <summary>The reason the last change could not be written, or null.</summary>
    public string? SaveError
    {
        get => _saveError;
        private set
        {
            if (SetProperty(ref _saveError, value))
            {
                OnPropertyChanged(nameof(HasSaveError));
            }
        }
    }

    /// <summary>True when <see cref="SaveError"/> is set.</summary>
    public bool HasSaveError => _saveError is not null;

    /// <summary>Opens settings.json for editing (creates an empty object file first if there is none).</summary>
    public IAsyncRelayCommand OpenSettingsFileCommand => _openFileCommand;

    /// <summary>Moves a broken settings file to a backup so defaults apply again; asks first.</summary>
    public IAsyncRelayCommand ResetSettingsFileCommand => _resetFileCommand;

    // ---- general ----

    /// <summary>Colour theme.</summary>
    public ThemeMode Theme
    {
        get => _shown.Theme;
        set => Commit(_shown.Theme == value, s => s with { Theme = value }, nameof(Theme));
    }

    /// <summary>
    /// The watch mode new tabs start in (<c>watchMode.default</c>, ADR 0838): Live reloads a file without unsaved edits at once,
    /// Monitored shows that a newer version is on disk, Static does not watch. Open tabs keep their own mode.
    /// </summary>
    public WatchMode WatchModeDefault
    {
        get => _shown.WatchModeDefault;
        set => Commit(_shown.WatchModeDefault == value, s => s with { WatchModeDefault = value }, nameof(WatchModeDefault));
    }

    /// <summary>Unsaved buffers survive quitting and are restored (hot exit).</summary>
    public bool HotExit
    {
        get => _shown.HotExit;
        set => Commit(_shown.HotExit == value, s => s with { HotExit = value }, nameof(HotExit));
    }

    /// <summary>Check for updates once after each start (ADR 0702); off by default.</summary>
    public bool CheckForUpdatesOnStartup
    {
        get => _shown.Updates.CheckOnStartup;
        set => Commit(_shown.Updates.CheckOnStartup == value, s => s with { Updates = s.Updates with { CheckOnStartup = value } }, nameof(CheckForUpdatesOnStartup));
    }

    /// <summary>The view a file opened from disk starts in (folio-4x5.15, ADR 0733); default Rendered.</summary>
    public DefaultViewMode DefaultViewMode
    {
        get => _shown.View.DefaultMode;
        set => Commit(_shown.View.DefaultMode == value, s => s with { View = s.View with { DefaultMode = value } }, nameof(DefaultViewMode));
    }

    /// <summary>How the marks of a change another program made stay on the page (<c>editor.changeMarks</c>, ADR 0834); default until the next change.</summary>
    public ChangeMarksMode ChangeMarks
    {
        get => _shown.Editor.ChangeMarks;
        set => Commit(_shown.Editor.ChangeMarks == value, s => s with { Editor = s.Editor with { ChangeMarks = value } }, nameof(ChangeMarks));
    }

    // ---- autosave ----

    /// <summary>Save a changed file automatically after <see cref="AutosaveDelayText"/> without typing (<c>autosave.enabled</c>).</summary>
    public bool AutosaveEnabled
    {
        get => _shown.Autosave.Enabled;
        set => Commit(_shown.Autosave.Enabled == value, s => s with { Autosave = s.Autosave with { Enabled = value } }, nameof(AutosaveEnabled));
    }

    /// <summary>True when the delay applies (autosave on and the file editable).</summary>
    public bool IsAutosaveDelayEnabled => _shown.Autosave.Enabled && IsEditable;

    /// <summary>Autosave quiet delay in seconds, as typed (stored in milliseconds, <c>autosave.delayMs</c>).</summary>
    public string AutosaveDelayText
    {
        get => _numeric[nameof(AutosaveDelayText)].Text;
        set => SetNumeric(nameof(AutosaveDelayText), value);
    }

    /// <summary>Why <see cref="AutosaveDelayText"/> cannot be used, or null.</summary>
    public string? AutosaveDelayError => _numeric[nameof(AutosaveDelayText)].Error;

    // ---- editor ----

    /// <summary>Wrap long lines.</summary>
    public bool WordWrap
    {
        get => _shown.Editor.WordWrap;
        set => Commit(_shown.Editor.WordWrap == value, s => s with { Editor = s.Editor with { WordWrap = value } }, nameof(WordWrap));
    }

    /// <summary>Show the minimap.</summary>
    public bool Minimap
    {
        get => _shown.Editor.Minimap;
        set => Commit(_shown.Editor.Minimap == value, s => s with { Editor = s.Editor with { Minimap = value } }, nameof(Minimap));
    }

    /// <summary>Show line numbers.</summary>
    public bool LineNumbers
    {
        get => _shown.Editor.LineNumbers;
        set => Commit(_shown.Editor.LineNumbers == value, s => s with { Editor = s.Editor with { LineNumbers = value } }, nameof(LineNumbers));
    }

    /// <summary>Editor font size in points, as typed.</summary>
    public string FontSizeText
    {
        get => _numeric[nameof(FontSizeText)].Text;
        set => SetNumeric(nameof(FontSizeText), value);
    }

    /// <summary>Why <see cref="FontSizeText"/> cannot be used, or null.</summary>
    public string? FontSizeError => _numeric[nameof(FontSizeText)].Error;

    /// <summary>Document zoom in percent, as typed ("125" or "125%"); shown as "125%".</summary>
    public string ZoomPercentText
    {
        get => _numeric[nameof(ZoomPercentText)].Text;
        set => SetNumeric(nameof(ZoomPercentText), value);
    }

    /// <summary>Why <see cref="ZoomPercentText"/> cannot be used, or null.</summary>
    public string? ZoomPercentError => _numeric[nameof(ZoomPercentText)].Error;

    // ---- accessibility (folio-4x5.16, ADR 0734) ----

    /// <summary>
    /// The interface sizes offered: 100% to 200% in 25% steps, plus the file's value when it is another one (a hand edit), so the
    /// list always shows what is in effect.
    /// </summary>
    public IReadOnlyList<SettingsChoice<double>> InterfaceScaleChoices
    {
        get
        {
            double current = _shown.Display.InterfaceScale;
            IEnumerable<double> values = ZoomLevels.InterfaceScaleSteps;
            if (!ZoomLevels.InterfaceScaleSteps.Any(v => v == current))
            {
                values = values.Append(current).Order();
            }

            return [.. values.Select(v => new SettingsChoice<double>(v, ZoomLevels.Percent(v)))];
        }
    }

    /// <summary>Interface size (<c>display.interfaceScale</c>): menus, tabs, the status bar, banners and Folio's windows.</summary>
    public double InterfaceScale
    {
        get => _shown.Display.InterfaceScale;
        set => Commit(_shown.Display.InterfaceScale == value, s => s with { Display = s.Display with { InterfaceScale = value } }, nameof(InterfaceScale));
    }

    /// <summary>Color tabs by git repository for this run (<c>display.colorTabsByRepository</c>, ADR 0823).</summary>
    public bool ColorTabsByRepository
    {
        get => _shown.Display.ColorTabsByRepository;
        set => Commit(_shown.Display.ColorTabsByRepository == value, s => s with { Display = s.Display with { ColorTabsByRepository = value } }, nameof(ColorTabsByRepository));
    }

    /// <summary>Show how files stand against Git (<c>git.status</c>, ADR 0873).</summary>
    public IssueIdSource IssueIdSource
    {
        get => _shown.Issues.Source;
        set => Commit(_shown.Issues.Source == value, s => s with { Issues = s.Issues with { Source = value } }, nameof(IssueIdSource));
    }

    public IReadOnlyList<SettingsChoice<IssueIdSource>> IssueIdSourceChoices => SettingsCatalog.IssueIdSourceChoices;

    public bool ShowGitStatus
    {
        get => _shown.Git.Status;
        set => Commit(_shown.Git.Status == value, s => s with { Git = s.Git with { Status = value } }, nameof(ShowGitStatus));
    }

    /// <summary>Multiply the interface size by the Windows text size (<c>display.followWindowsTextSize</c>).</summary>
    public bool FollowWindowsTextSize
    {
        get => _shown.Display.FollowWindowsTextSize;
        set => Commit(_shown.Display.FollowWindowsTextSize == value, s => s with { Display = s.Display with { FollowWindowsTextSize = value } }, nameof(FollowWindowsTextSize));
    }

    /// <summary>
    /// What the interface is drawn at and why, for example "Windows text size 125%: Folio's interface is drawn at 188%."
    /// </summary>
    public string InterfaceScaleSummary
    {
        get
        {
            double windows = _display?.WindowsTextScale ?? 1.0;
            double effective = ZoomLevels.EffectiveInterfaceScale(_shown.Display, windows);
            string source = _display is null
                ? string.Empty
                : _shown.Display.FollowWindowsTextSize
                    ? $"Windows text size {ZoomLevels.Percent(windows)}: "
                    : $"Windows text size {ZoomLevels.Percent(windows)} (not followed): ";
            string capped = ZoomLevels.Same(effective, ZoomLevels.MaxEffectiveInterfaceScale)
                && _shown.Display.InterfaceScale * (_shown.Display.FollowWindowsTextSize ? windows : 1.0) > ZoomLevels.MaxEffectiveInterfaceScale
                ? " (the largest size)"
                : string.Empty;
            return $"{source}Folio's interface is drawn at {ZoomLevels.Percent(effective)}{capped}.";
        }
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => _dispatcher.Post(() =>
    {
        if (!_disposed)
        {
            OnPropertyChanged(nameof(InterfaceScaleSummary));
        }
    });

    // ---- rendering ----

    /// <summary>Load remote images and other remote content in Markdown previews without asking per document.</summary>
    public bool AllowRemoteContent
    {
        get => _shown.Markdown.AllowRemoteContent;
        set => Commit(_shown.Markdown.AllowRemoteContent == value, s => s with { Markdown = s.Markdown with { AllowRemoteContent = value } }, nameof(AllowRemoteContent));
    }

    /// <summary>Apply the user's <c>styles\preview.css</c> to rendered Markdown and CSV previews (ADR 0271).</summary>
    public bool CustomCss
    {
        get => _shown.Markdown.CustomCss;
        set => Commit(_shown.Markdown.CustomCss == value, s => s with { Markdown = s.Markdown with { CustomCss = value } }, nameof(CustomCss));
    }

    /// <summary>Run scripts in HTML documents by default (a per-document toggle overrides).</summary>
    public bool ScriptsEnabledByDefault
    {
        get => _shown.Html.ScriptsEnabledByDefault;
        set => Commit(_shown.Html.ScriptsEnabledByDefault == value, s => s with { Html = s.Html with { ScriptsEnabledByDefault = value } }, nameof(ScriptsEnabledByDefault));
    }

    /// <summary>Load remote content in every HTML document without asking per document (ADR 0404).</summary>
    public bool HtmlAllowRemoteContent
    {
        get => _shown.Html.AllowRemoteContent;
        set => Commit(_shown.Html.AllowRemoteContent == value, s => s with { Html = s.Html with { AllowRemoteContent = value } }, nameof(HtmlAllowRemoteContent));
    }

    // ---- printing and PDF export (ADR 0610) ----

    /// <summary>Paper size of an exported PDF.</summary>
    public PrintPageSize PrintPageSize
    {
        get => _shown.Print.PageSize;
        set => Commit(_shown.Print.PageSize == value, s => s with { Print = s.Print with { PageSize = value } }, nameof(PrintPageSize));
    }

    /// <summary>Page orientation of an exported PDF.</summary>
    public PrintOrientation PrintOrientation
    {
        get => _shown.Print.Orientation;
        set => Commit(_shown.Print.Orientation == value, s => s with { Print = s.Print with { Orientation = value } }, nameof(PrintOrientation));
    }

    /// <summary>Print and PDF margin in millimetres, as typed.</summary>
    public string PrintMarginMmText
    {
        get => _numeric[nameof(PrintMarginMmText)].Text;
        set => SetNumeric(nameof(PrintMarginMmText), value);
    }

    /// <summary>Why <see cref="PrintMarginMmText"/> cannot be used, or null.</summary>
    public string? PrintMarginMmError => _numeric[nameof(PrintMarginMmText)].Error;

    /// <summary>Print background colours as shown.</summary>
    public bool PrintBackgrounds
    {
        get => _shown.Print.Backgrounds;
        set => Commit(_shown.Print.Backgrounds == value, s => s with { Print = s.Print with { Backgrounds = value } }, nameof(PrintBackgrounds));
    }

    /// <summary>Whether Print and PDF use the light theme (folio-pq3, ADR 0614) or the theme the document is shown in.</summary>
    public PrintTheme PrintTheme
    {
        get => _shown.Print.Theme;
        set => Commit(_shown.Print.Theme == value, s => s with { Print = s.Print with { Theme = value } }, nameof(PrintTheme));
    }

    /// <summary>Print a header (title, date) and footer (page number).</summary>
    public bool PrintHeaderAndFooter
    {
        get => _shown.Print.HeaderAndFooter;
        set => Commit(_shown.Print.HeaderAndFooter == value, s => s with { Print = s.Print with { HeaderAndFooter = value } }, nameof(PrintHeaderAndFooter));
    }

    // ---- large files ----

    /// <summary>Files larger than this many MiB open without live preview, as typed.</summary>
    public string PreviewThresholdMibText
    {
        get => _numeric[nameof(PreviewThresholdMibText)].Text;
        set => SetNumeric(nameof(PreviewThresholdMibText), value);
    }

    /// <summary>Why <see cref="PreviewThresholdMibText"/> cannot be used, or null.</summary>
    public string? PreviewThresholdError => _numeric[nameof(PreviewThresholdMibText)].Error;

    // ---- local history (ADR 0833) ----

    /// <summary>Keep versions of open files (<c>history.enabled</c>). Off stops recording at once; existing history stays.</summary>
    public bool HistoryEnabled
    {
        get => _shown.History.Enabled;
        set => Commit(_shown.History.Enabled == value, s => s with { History = s.History with { Enabled = value } }, nameof(HistoryEnabled));
    }

    /// <summary>
    /// Writes the history limits typed since the last time: the user left the field, pressed Enter, used the +/- buttons or closed the
    /// window (folio-yzu.4). Until then a limit is only checked, not written: "1" on the way to "150" would let a history clean-up
    /// delete versions for good. A limit that is not valid is not written and keeps its error.
    /// </summary>
    public IRelayCommand CommitHistoryLimitsCommand { get; }

    /// <summary>Days versions are kept, as typed (<c>history.maxAgeDays</c>).</summary>
    public string HistoryMaxAgeDaysText
    {
        get => _numeric[nameof(HistoryMaxAgeDaysText)].Text;
        set => SetNumeric(nameof(HistoryMaxAgeDaysText), value);
    }

    /// <summary>Why <see cref="HistoryMaxAgeDaysText"/> cannot be used, or null.</summary>
    public string? HistoryMaxAgeDaysError => _numeric[nameof(HistoryMaxAgeDaysText)].Error;

    /// <summary>Versions kept per file, as typed (<c>history.maxVersionsPerFile</c>).</summary>
    public string HistoryMaxVersionsText
    {
        get => _numeric[nameof(HistoryMaxVersionsText)].Text;
        set => SetNumeric(nameof(HistoryMaxVersionsText), value);
    }

    /// <summary>Why <see cref="HistoryMaxVersionsText"/> cannot be used, or null.</summary>
    public string? HistoryMaxVersionsError => _numeric[nameof(HistoryMaxVersionsText)].Error;

    /// <summary>Space for all history in MiB, as typed (stored in bytes, <c>history.maxTotalBytes</c>).</summary>
    public string HistoryMaxTotalMibText
    {
        get => _numeric[nameof(HistoryMaxTotalMibText)].Text;
        set => SetNumeric(nameof(HistoryMaxTotalMibText), value);
    }

    /// <summary>Why <see cref="HistoryMaxTotalMibText"/> cannot be used, or null.</summary>
    public string? HistoryMaxTotalError => _numeric[nameof(HistoryMaxTotalMibText)].Error;

    // ---- file associations (an installed Folio applies them to the registry: Core ShellIntegrationFollower, ADR 0724) ----

    /// <summary>Offer Folio for Markdown files ("Open with", "Open with Folio"; never the default app, ADR 0720).</summary>
    public bool AssociateMarkdown
    {
        get => _shown.FileAssociations.Markdown;
        set => Commit(_shown.FileAssociations.Markdown == value, s => s with { FileAssociations = s.FileAssociations with { Markdown = value } }, nameof(AssociateMarkdown));
    }

    /// <summary>Offer Folio for HTML files ("Open with", "Open with Folio"; never the default app, ADR 0720).</summary>
    public bool AssociateHtml
    {
        get => _shown.FileAssociations.Html;
        set => Commit(_shown.FileAssociations.Html == value, s => s with { FileAssociations = s.FileAssociations with { Html = value } }, nameof(AssociateHtml));
    }

    /// <summary>Offer Folio for LaTeX files (<c>.tex</c>; "Open with", "Open with Folio"; never the default app, ADR 0828).</summary>
    public bool AssociateLatex
    {
        get => _shown.FileAssociations.Latex;
        set => Commit(_shown.FileAssociations.Latex == value, s => s with { FileAssociations = s.FileAssociations with { Latex = value } }, nameof(AssociateLatex));
    }

    /// <summary>Offer Folio for text and config files (<c>.txt .log .json .yaml .yml .toml .ini .xml</c>; never the default app, ADR 0839).</summary>
    public bool AssociateText
    {
        get => _shown.FileAssociations.Text;
        set => Commit(_shown.FileAssociations.Text == value, s => s with { FileAssociations = s.FileAssociations with { Text = value } }, nameof(AssociateText));
    }

    /// <summary>
    /// "Open with Folio" in File Explorer's menu for folders and folder backgrounds (<c>fileAssociations.folders</c>; opt-in,
    /// default off, ADR 0737).
    /// </summary>
    public bool AssociateFolders
    {
        get => _shown.FileAssociations.Folders;
        set => Commit(_shown.FileAssociations.Folders == value, s => s with { FileAssociations = s.FileAssociations with { Folders = value } }, nameof(AssociateFolders));
    }

    // ---- the folio command (an installed Folio follows it: Core ShellIntegrationFollower, ADR 0731) ----

    /// <summary>Put the <c>folio</c> command on the user's PATH (<c>shell.folioOnPath</c>; opt-in, default off).</summary>
    public bool FolioOnPath
    {
        get => _shown.Shell.FolioOnPath;
        set => Commit(_shown.Shell.FolioOnPath == value, s => s with { Shell = s.Shell with { FolioOnPath = value } }, nameof(FolioOnPath));
    }

    /// <summary>
    /// Show Markdown files in File Explorer's preview pane with Folio's renderer (<c>shell.explorerPreview</c>; opt-in,
    /// default off; an installed Folio registers or removes the handler for this user, ADR 0736).
    /// </summary>
    public bool ExplorerPreview
    {
        get => _shown.Shell.ExplorerPreview;
        set => Commit(_shown.Shell.ExplorerPreview == value, s => s with { Shell = s.Shell with { ExplorerPreview = value } }, nameof(ExplorerPreview));
    }

    /// <summary>Stops following the store. Raised <see cref="Disposed"/> once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _store.Changed -= OnStoreChanged;
        _store.DiagnosticsChanged -= OnStoreDiagnosticsChanged;
        DisposeConnections();
        Eponine?.Dispose();
        if (_display is not null)
        {
            _display.Changed -= OnDisplayChanged;
        }

        Disposed?.Invoke(this, EventArgs.Empty);
    }

    // ---- writing ----

    private void Commit(bool unchanged, Func<FolioSettings, FolioSettings> change, string propertyName)
    {
        if (unchanged || _disposed)
        {
            return;
        }

        SettingsUpdateResult result = _store.Update(change);
        SaveError = result.Success ? null : result.Error;
        Reload(); // Shows what the store holds now: the new value, or the old one when the write was refused.
        OnPropertyChanged(propertyName);
    }

    private void SetNumeric(string key, string? text)
    {
        NumericField field = _numeric[key];
        text ??= string.Empty;
        field.Text = text;
        NumericParse parsed = field.Parse(text);
        field.Error = parsed.Error;
        field.IsEdited = field.CommitsOnLeave;
        NotifyField(key);
        if (!field.CommitsOnLeave && parsed.Change is { } change)
        {
            SettingsUpdateResult result = _store.Update(change);
            SaveError = result.Success ? null : result.Error;
            Reload();
        }
    }

    private void CommitEditedNumbers()
    {
        if (_disposed)
        {
            return;
        }

        foreach (NumericField field in _numeric.Values)
        {
            if (!field.IsEdited)
            {
                continue;
            }

            field.IsEdited = false;
            if (field.Parse(field.Text).Change is { } change)
            {
                SettingsUpdateResult result = _store.Update(change);
                SaveError = result.Success ? null : result.Error;
                Reload();
            }
        }
    }

    // ---- reading ----

    private void OnStoreChanged(object? sender, SettingsChangedEventArgs e) => _dispatcher.Post(Reload);

    private void OnStoreDiagnosticsChanged(object? sender, SettingsDiagnosticsChangedEventArgs e) => _dispatcher.Post(Reload);

    /// <summary>Takes the store's current settings and diagnostics into the window. UI thread.</summary>
    private void Reload()
    {
        if (_disposed)
        {
            return;
        }

        FolioSettings previous = _shown;
        FolioSettings now = _store.Current;
        _shown = now;
        foreach ((string key, NumericField field) in _numeric)
        {
            string stored = field.Format(now);
            NumericParse typed = field.Parse(field.Text);
            bool typedMatchesStore = typed.Change is { } change && change(now).Equals(now);
            bool storedKeyUnchanged = field.Format(previous) == stored;
            if (typedMatchesStore)
            {
                field.Error = null; // The text means the stored value: keep how the user wrote it.
            }
            else if (typed.Error is not null && storedKeyUnchanged)
            {
                // The user is part way through typing something invalid and the file did not change this key: leave it.
            }
            else if (field.IsEdited)
            {
                // Typed but not written yet (CommitHistoryLimitsCommand): leave it.
                field.Error = typed.Error;
            }
            else
            {
                field.Text = stored;
                field.Error = null;
            }

            NotifyField(key);
        }

        RefreshDiagnostics();
        UserHistoryExclusions?.Sync();
        UserHistoryExclusions?.NotifyCanEditChanged();
        ExcludedFolders?.Sync();
        ExcludedFolders?.NotifyCanEditChanged();
        LinkSites?.Sync();
        LinkSites?.NotifyCanEditChanged();
        OpenRequestFolderList?.Sync();
        OpenRequestFolderList?.NotifyCanEditChanged();
        Shortcuts?.Sync();
        Eponine?.Sync();
        RefreshRows();
        OnPropertyChanged(string.Empty);
    }

    private void RefreshDiagnostics()
    {
        IReadOnlyList<SettingsDiagnostic> diagnostics = _store.Diagnostics;
        _diagnosticLines = [.. diagnostics.Select(DescribeDiagnostic)];
        bool blocking = diagnostics.Any(d => d.Severity == SettingsDiagnosticSeverity.Error);
        _hasBlockingProblem = blocking;
        _resetFileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(DiagnosticLines));
        OnPropertyChanged(nameof(HasDiagnostics));
        OnPropertyChanged(nameof(HasBlockingProblem));
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsAutosaveDelayEnabled));
    }

    private static string DescribeDiagnostic(SettingsDiagnostic d)
    {
        string severity = d.Severity switch
        {
            SettingsDiagnosticSeverity.Error => "Error",
            SettingsDiagnosticSeverity.Warning => "Warning",
            _ => "Note",
        };
        return d.Key is null ? $"{severity}: {d.Message}" : $"{severity} ({d.Key}): {d.Message}";
    }

    private void NotifyField(string key)
    {
        OnPropertyChanged(key);
        OnPropertyChanged(key switch
        {
            nameof(FontSizeText) => nameof(FontSizeError),
            nameof(ZoomPercentText) => nameof(ZoomPercentError),
            nameof(AutosaveDelayText) => nameof(AutosaveDelayError),
            nameof(PrintMarginMmText) => nameof(PrintMarginMmError),
            nameof(HistoryMaxAgeDaysText) => nameof(HistoryMaxAgeDaysError),
            nameof(HistoryMaxVersionsText) => nameof(HistoryMaxVersionsError),
            nameof(HistoryMaxTotalMibText) => nameof(HistoryMaxTotalError),
            _ => nameof(PreviewThresholdError),
        });
    }

    // ---- commands ----

    private async Task OpenSettingsFileAsync()
    {
        if (_openFile is null)
        {
            return;
        }

        string path = _store.FilePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // CreateNew: never replaces an existing file. An empty object is valid settings (all defaults).
            using var created = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            await created.WriteAsync("{\n}\n"u8.ToArray()).ConfigureAwait(true);
        }
        catch (IOException) when (File.Exists(path))
        {
            // It exists already: just open it.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync("Could not open settings.json", ex.Message).ConfigureAwait(true);
            return;
        }

        await _openFile(path).ConfigureAwait(true);
    }

    private async Task ResetSettingsFileAsync()
    {
        string path = _store.FilePath;
        if (!File.Exists(path))
        {
            return;
        }

        string backup = path + ".invalid-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
            "Reset settings",
            "settings.json cannot be used, so Folio is running with its last good settings and will not change the file." + Environment.NewLine + Environment.NewLine +
            "Reset moves the file to " + Path.GetFileName(backup) + " (nothing is deleted) and Folio starts a new settings file with defaults.",
            "Reset")).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        try
        {
            ExclusiveMove.MoveFile(path, backup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync("Could not reset settings.json", ex.Message).ConfigureAwait(true);
            return;
        }

        // The store notices the missing file through its watcher and reports defaults and no diagnostics.
        SaveError = null;
    }

    // ---- parsing ----

    private sealed class NumericField(Func<FolioSettings, string> format, Func<string, NumericParse> parse)
    {
        public Func<FolioSettings, string> Format { get; } = format;

        public Func<string, NumericParse> Parse { get; } = parse;

        public string Text { get; set; } = string.Empty;

        public string? Error { get; set; }

        /// <summary>Written by <see cref="CommitHistoryLimitsCommand"/>, not at every keystroke.</summary>
        public bool CommitsOnLeave { get; init; }

        /// <summary>For <see cref="CommitsOnLeave"/>: typed since it was last written or left.</summary>
        public bool IsEdited { get; set; }
    }

    private readonly record struct NumericParse(Func<FolioSettings, FolioSettings>? Change, string? Error);

    private static NumericParse ParseInt(string text, int min, int max, string name, string unit, Func<int, Func<FolioSettings, FolioSettings>> change)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, Culture, out int value))
        {
            return new NumericParse(null, $"{name} must be a whole number of {unit} from {min.ToString(Culture)} to {max.ToString(Culture)}.");
        }

        return value < min || value > max
            ? new NumericParse(null, $"{name} must be from {min.ToString(Culture)} to {max.ToString(Culture)} {unit}.")
            : new NumericParse(change(value), null);
    }

    private static NumericParse ParseDouble(string text, double min, double max, string name, string unit, Func<double, Func<FolioSettings, FolioSettings>> change)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.Float, Culture, out double value) || !double.IsFinite(value))
        {
            return new NumericParse(null, $"{name} must be a number of {unit} from {FormatNumber(min)} to {FormatNumber(max)}.");
        }

        return value < min || value > max
            ? new NumericParse(null, $"{name} must be from {FormatNumber(min)} to {FormatNumber(max)} {unit}.")
            : new NumericParse(change(value), null);
    }

    private static NumericParse ParseThreshold(string text)
    {
        double minMib = LargeFileSettings.MinPreviewThresholdBytes / BytesPerMib;
        double maxMib = LargeFileSettings.MaxPreviewThresholdBytes / BytesPerMib;
        string range = $"from {FormatNumber(minMib)} to {maxMib.ToString("N0", Culture)} MiB";
        if (!double.TryParse(text.Trim(), NumberStyles.Float, Culture, out double mib) || !double.IsFinite(mib))
        {
            return new NumericParse(null, "The large-file threshold must be a number of MiB " + range + ".");
        }

        double bytes = Math.Round(mib * BytesPerMib);
        if (bytes < LargeFileSettings.MinPreviewThresholdBytes || bytes > LargeFileSettings.MaxPreviewThresholdBytes)
        {
            return new NumericParse(null, "The large-file threshold must be " + range + ".");
        }

        long value = (long)bytes;
        return new NumericParse(s => s with { LargeFile = s.LargeFile with { PreviewThresholdBytes = value } }, null);
    }

    private static NumericParse ParseHistoryTotal(string text)
    {
        double minMib = HistorySettings.MinMaxTotalBytes / BytesPerMib;
        double maxMib = HistorySettings.MaxMaxTotalBytes / BytesPerMib;
        string range = $"from {FormatNumber(minMib)} to {maxMib.ToString("N0", Culture)} MiB";
        if (!double.TryParse(text.Trim(), NumberStyles.Float, Culture, out double mib) || !double.IsFinite(mib))
        {
            return new NumericParse(null, "Space for history must be a number of MiB " + range + ".");
        }

        double bytes = Math.Round(mib * BytesPerMib);
        if (bytes < HistorySettings.MinMaxTotalBytes || bytes > HistorySettings.MaxMaxTotalBytes)
        {
            return new NumericParse(null, "Space for history must be " + range + ".");
        }

        long value = (long)bytes;
        return new NumericParse(s => s with { History = s.History with { MaxTotalBytes = value } }, null);
    }

    private static string FormatNumber(double value) => value.ToString("0.######", Culture);

    private static string StripPercent(string text)
    {
        string trimmed = text.Trim();
        return trimmed.EndsWith('%') ? trimmed[..^1].TrimEnd() : trimmed;
    }
}
