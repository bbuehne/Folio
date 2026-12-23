using CommunityToolkit.Mvvm.Input;
using Folio.Core.Changes;
using Folio.ViewModels.ExternalChanges;

namespace Folio.ViewModels;

/// <summary>
/// The tab's watch mode (ADR 0838): <see cref="WatchMode.Live"/>, <see cref="WatchMode.Monitored"/> or <see cref="WatchMode.Static"/>.
/// The tab owns it; its <see cref="ExternalChanges.ExternalChangeViewModel"/> follows it (state machine, file watch). A new tab
/// starts with the <c>watchMode.default</c> setting when the change service first tracks it; session restore sets the saved mode
/// before that (owner decision q50).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private WatchMode _watchMode = WatchMode.Live;
    private bool _watchModeSet;
    private RelayCommand<WatchMode>? _setWatchModeCommand;

    /// <summary>
    /// How this tab follows its file on disk. Setting it takes effect at once (ADR 0838): Static stops the watch, leaving Static
    /// watches again and re-checks the file, Live to Monitored stops pending automatic reloads.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a defined <see cref="Core.Changes.WatchMode"/>.</exception>
    public WatchMode WatchMode
    {
        get => _watchMode;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown watch mode.");
            }

            _watchModeSet = true;
            bool held = _isOnHold;
            _isOnHold = false; // choosing a mode ends a hold; both change before anyone is told, so Monitored never loads on the way
            if (SetProperty(ref _watchMode, value))
            {
                if (!held)
                {
                    OnPropertyChanged(nameof(EffectiveWatchMode));
                    OnWatchProblemChanged();
                }
            }

            if (held)
            {
                OnHoldChanged();
            }
        }
    }

    /// <summary>The words for the mode changed, because the mode did or because the file can (or cannot) be watched now.</summary>
    internal void OnWatchProblemChanged()
    {
        OnPropertyChanged(nameof(WatchModeDescription));
        OnPropertyChanged(nameof(WatchModeLabel));
        OnPropertyChanged(nameof(TabAccessibleDescription));
        OnPropertyChanged(nameof(WatchModeAccessibleName));
    }

    /// <summary>
    /// The mode in words for the tab's accessible description and tooltip ("Static: not watching for changes", ADR 0838
    /// accessibility).
    /// </summary>
    /// <remarks>When the file cannot be watched it says that instead (<see cref="ExternalChangeViewModel.WatchProblem"/>, folio-yzu.4).</remarks>
    public string WatchModeDescription =>
        ExternalChange.WatchProblem is { } problem ? $"{LabelFor(_watchMode)}, but not watching: {problem}"
        : _waitingChartData is { } data ? $"{DescribeWatchMode(_watchMode, _isOnHold)}. Chart data changed on disk: {data}. {(_isOnHold ? "Resume updates" : "Live")} shows it"
        : DescribeWatchMode(_watchMode, _isOnHold);

    private string? _waitingChartData;

    /// <summary>
    /// What a chart of the document reads and what is newer on disk while the tab does not take changes by itself (ADR 0310 addendum):
    /// a file name or "2 data files"; null for nothing. Part of <see cref="WatchModeDescription"/>.
    /// </summary>
    internal void NoteWaitingChartData(string? what)
    {
        if (!string.Equals(_waitingChartData, what, StringComparison.Ordinal))
        {
            _waitingChartData = what;
            OnPropertyChanged(nameof(WatchModeDescription));
            OnPropertyChanged(nameof(TabAccessibleDescription));
        }
    }

    /// <summary>
    /// The tab's accessible description (UI Automation HelpText): the full path or "Unsaved document", then the watch mode in words
    /// ("C:\\notes.md. Static: not watching for changes", ADR 0838 accessibility).
    /// </summary>
    public string TabAccessibleDescription => $"{TabToolTip}. {WatchModeDescription}";

    /// <summary>
    /// The mode's name alone ("Live", "Monitored", "Static"), "On hold" (ADR 0872), or "Not watching" while the file cannot be
    /// watched: the status bar item's text.
    /// </summary>
    public string WatchModeLabel => ExternalChange.WatchProblem is not null ? "Not watching" : _isOnHold ? "On hold" : LabelFor(_watchMode);

    /// <summary>"Watch mode: Live": the status bar item's accessible name (the value is part of the name, ADR 0838 accessibility).</summary>
    public string WatchModeAccessibleName =>
        $"Watch mode: {LabelFor(_watchMode)}{(_isOnHold ? ", on hold" : string.Empty)}{(ExternalChange.WatchProblem is null ? string.Empty : ", not watching")}";

    /// <summary>Sets <see cref="WatchMode"/> to the command parameter (tab menu, status bar, Changes menu, palette).</summary>
    public IRelayCommand<WatchMode> SetWatchModeCommand => _setWatchModeCommand ??= new RelayCommand<WatchMode>(mode => WatchMode = mode);

    /// <summary>True once the mode was set (restored from the session, chosen by the user, or the default applied on first tracking).</summary>
    internal bool IsWatchModeSet => _watchModeSet;

    /// <summary>The mode's name: "Live", "Monitored" or "Static".</summary>
    public static string LabelFor(WatchMode mode) => mode switch
    {
        WatchMode.Monitored => "Monitored",
        WatchMode.Static => "Static",
        _ => "Live",
    };

    /// <summary>"Live: …", "Monitored: …", "Static: …": the words for a mode.</summary>
    public static string DescribeWatchMode(WatchMode mode, bool onHold = false) => mode switch
    {
        WatchMode.Live when onHold => "Live, on hold: newer versions wait until you choose Resume updates",
        WatchMode.Monitored => "Monitored: shows when a newer version is on disk",
        WatchMode.Static => "Static: not watching for changes",
        _ => "Live: changes on disk show automatically",
    };

    /// <summary>A new tab starts with <paramref name="defaultMode"/> (the setting) unless its mode was already set.</summary>
    internal void ApplyDefaultWatchMode(WatchMode defaultMode)
    {
        if (!_watchModeSet)
        {
            WatchMode = defaultMode;
        }
    }
}
