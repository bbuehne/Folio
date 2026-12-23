using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Changes;
using Folio.ViewModels.History;

namespace Folio.ViewModels.Activity;

/// <summary>What happened last to a file in the activity feed (ADR 0835).</summary>
public enum ActivityKind
{
    /// <summary>The file appeared (created, or back after a deletion).</summary>
    Created = 0,

    /// <summary>The file was written (size, time or, for an open tab, content changed).</summary>
    Changed,

    /// <summary>The file was deleted (or its folder was).</summary>
    Deleted,

    /// <summary>The file was renamed or moved to this path; <see cref="ActivityRowViewModel.RenamedFrom"/> says from where.</summary>
    Renamed,
}

/// <summary>
/// One file in the activity feed (ADR 0835): its name and folder relative to the workspace root, what happened last, how many
/// changes this session, when, whether it is open in a tab, and its size when the folder watch reported one. Never read from the
/// file itself. UI thread only; the feed updates it.
/// </summary>
public sealed class ActivityRowViewModel : ObservableObject
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;

    private readonly ActivityFeedViewModel _feed;
    private string _fullPath;
    private string _relativePath;
    private ActivityKind _kind;
    private string? _renamedFrom;
    private int _count;
    private DateTimeOffset _lastTime;
    private long? _size;
    private bool _isOpenInTab;
    private bool _canShowChanges;
    private WatchMode? _tabWatchMode;
    private bool _tabOnHold; // ADR 0872
    private string _timeText = string.Empty;

    internal ActivityRowViewModel(ActivityFeedViewModel feed, string fullPath, string relativePath)
    {
        _feed = feed;
        _fullPath = fullPath;
        _relativePath = relativePath;
        OpenCommand = new AsyncRelayCommand(() => _feed.OpenAsync(this));
        ShowChangesCommand = new AsyncRelayCommand(() => _feed.ShowChangesAsync(this), () => CanShowChanges);
    }

    /// <summary>The file's full path.</summary>
    public string FullPath => _fullPath;

    /// <summary>The path from the workspace root with Windows separators ("docs\a.md"); the full path for a file outside it.</summary>
    public string RelativePath => _relativePath;

    /// <summary>The file name.</summary>
    public string Name => Path.GetFileName(_relativePath);

    /// <summary>The folder from the workspace root ("docs"), empty for a file at the root; the full folder for a file outside it.</summary>
    public string Folder => Path.GetDirectoryName(_relativePath) ?? string.Empty;

    /// <summary>What happened last.</summary>
    public ActivityKind Kind => _kind;

    /// <summary>For <see cref="ActivityKind.Renamed"/>: the previous path, relative as <see cref="RelativePath"/>; else null.</summary>
    public string? RenamedFrom => _renamedFrom;

    /// <summary>"Created", "Changed", "Deleted", "Renamed from docs\old.md".</summary>
    public string KindText => _kind switch
    {
        ActivityKind.Created => "Created",
        ActivityKind.Deleted => "Deleted",
        ActivityKind.Renamed => _renamedFrom is { } from ? "Renamed from " + from : "Renamed",
        _ => "Changed",
    };

    /// <summary>How many changes the feed saw to this file in this session (a burst the watch coalesces counts once).</summary>
    public int Count => _count;

    /// <summary>"1 change", "4 changes".</summary>
    public string CountText => _count == 1 ? "1 change" : _count.ToString(Culture) + " changes";

    /// <summary>When the last change was observed.</summary>
    public DateTimeOffset LastTime => _lastTime;

    /// <summary>"just now", "12 s ago", "5 min ago", "3 h ago", or a date and time; kept current by <see cref="ActivityFeedViewModel.RefreshTimes"/>.</summary>
    public string TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>The exact local time, for the tooltip.</summary>
    public string AbsoluteTimeText => _lastTime.ToLocalTime().ToString("dddd, d MMMM yyyy HH:mm:ss", Culture);

    /// <summary>The size the folder watch saw with the last change (no file is opened for it), or null when it did not report one.</summary>
    public long? Size => _size;

    /// <summary>"1.2 KB", or empty without a size.</summary>
    public string SizeText => _size is { } size ? HistoryItemViewModel.FormatBytes(size) : string.Empty;

    /// <summary>True while a tab (in any window) shows the file.</summary>
    public bool IsOpenInTab => _isOpenInTab;

    /// <summary>
    /// The watch mode of the tab that shows the file (ADR 0838: the row shows it, since the feed lists a Static tab's file from the
    /// folder watch), or null when no tab shows it.
    /// </summary>
    public WatchMode? TabWatchMode => _tabWatchMode;

    /// <summary>"Tab: Live" for a file open in a tab, empty otherwise (the row's subtle mode line; the accessible name already carries the full words).</summary>
    public string WatchModeText => _tabWatchMode is { } mode ? $"Tab: {DocumentTabViewModel.LabelFor(mode)}{(_tabOnHold ? ", on hold" : string.Empty)}" : string.Empty;

    /// <summary>"Go to tab" for an open file, "Open" otherwise: the panel's label for <see cref="OpenCommand"/>.</summary>
    public string OpenText => _isOpenInTab ? "Go to tab" : "Open";

    /// <summary>
    /// True when Show changes applies: the file is open in a tab that keeps local history (ADR 0833), and it was not deleted. Whether
    /// an outside write of it is actually in history is found out when the user asks (the answer is in the feed's status).
    /// </summary>
    public bool CanShowChanges => _canShowChanges;

    /// <summary>
    /// Why Show changes is not offered, for the row's tooltip and the screen reader: for a file that is not open, that changes are
    /// diffable from its next write once it is open. Empty when Show changes is offered.
    /// </summary>
    public string ChangesNote => _canShowChanges
        ? string.Empty
        : _kind == ActivityKind.Deleted
            ? string.Empty
            : _isOpenInTab
                ? "Local history is not available for this tab, so its changes cannot be shown."
                : "Not open: open it to see its changes from the next write on.";

    /// <summary>What a screen reader says for the row: "a.md, docs, Changed, 3 changes, 12 s ago, open in a tab".</summary>
    public string AccessibleName => string.Join(", ", new[]
    {
        Name,
        Folder.Length > 0 ? Folder : "folder root",
        KindText,
        CountText,
        TimeText,
        SizeText,
        _isOpenInTab ? "open in a tab" : string.Empty,
        _tabWatchMode is { } mode ? DocumentTabViewModel.DescribeWatchMode(mode, _tabOnHold) : string.Empty,
    }.Where(s => s.Length > 0));

    /// <summary>Open the file in a tab, or go to its tab.</summary>
    public IAsyncRelayCommand OpenCommand { get; }

    /// <summary>Show the version before the newest outside write against the current text (open files only).</summary>
    public IAsyncRelayCommand ShowChangesCommand { get; }

    /// <summary>The feed's order: higher is newer activity.</summary>
    internal long Sequence { get; private set; }

    /// <summary>Whether the row matches the feed's name filter (set by the feed).</summary>
    internal bool MatchesFilter { get; set; } = true;

    internal void Record(ActivityKind kind, string? renamedFrom, DateTimeOffset time, long? size, long sequence)
    {
        _kind = kind;
        _renamedFrom = kind == ActivityKind.Renamed ? renamedFrom : null;
        _count++;
        _lastTime = time;
        if (size is not null || kind == ActivityKind.Deleted)
        {
            _size = kind == ActivityKind.Deleted ? null : size;
        }

        Sequence = sequence;
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(RenamedFrom));
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(LastTime));
        OnPropertyChanged(nameof(AbsoluteTimeText));
        OnPropertyChanged(nameof(Size));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(ChangesNote));
        OnPropertyChanged(nameof(AccessibleName));
    }

    /// <summary>The file now lives at <paramref name="fullPath"/> (it, or a folder above it, was renamed).</summary>
    internal void MoveTo(string fullPath, string relativePath)
    {
        _fullPath = fullPath;
        _relativePath = relativePath;
        OnPropertyChanged(nameof(FullPath));
        OnPropertyChanged(nameof(RelativePath));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Folder));
        OnPropertyChanged(nameof(AccessibleName));
    }

    internal void SetOpenState(bool isOpenInTab, bool canShowChanges, WatchMode? tabWatchMode = null, bool tabOnHold = false)
    {
        canShowChanges &= _kind != ActivityKind.Deleted;
        tabWatchMode = isOpenInTab ? tabWatchMode : null;
        if (_isOpenInTab == isOpenInTab && _canShowChanges == canShowChanges && _tabWatchMode == tabWatchMode && _tabOnHold == tabOnHold)
        {
            return;
        }

        _isOpenInTab = isOpenInTab;
        _canShowChanges = canShowChanges;
        _tabWatchMode = tabWatchMode;
        _tabOnHold = tabOnHold;
        OnPropertyChanged(nameof(TabWatchMode));
        OnPropertyChanged(nameof(WatchModeText));
        OnPropertyChanged(nameof(IsOpenInTab));
        OnPropertyChanged(nameof(OpenText));
        OnPropertyChanged(nameof(CanShowChanges));
        OnPropertyChanged(nameof(ChangesNote));
        OnPropertyChanged(nameof(AccessibleName));
        ShowChangesCommand.NotifyCanExecuteChanged();
    }

    internal void UpdateTime(DateTimeOffset now)
    {
        string before = _timeText;
        TimeText = Relative(now);
        if (!string.Equals(before, _timeText, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(AccessibleName));
        }
    }

    private string Relative(DateTimeOffset now)
    {
        TimeSpan age = now - _lastTime;
        if (age < TimeSpan.FromSeconds(5))
        {
            return "just now";
        }

        if (age < TimeSpan.FromMinutes(1))
        {
            return ((int)age.TotalSeconds).ToString(Culture) + " s ago";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return ((int)age.TotalMinutes).ToString(Culture) + " min ago";
        }

        DateTimeOffset local = _lastTime.ToLocalTime();
        return local.Date == now.ToLocalTime().Date
            ? ((int)age.TotalHours).ToString(Culture) + " h ago"
            : local.ToString("d MMM HH:mm", Culture);
    }
}
