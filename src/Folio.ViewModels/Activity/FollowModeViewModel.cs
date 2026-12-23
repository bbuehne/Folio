using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Changes;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Activity;

/// <summary>What the user did in the window, as the shell or the window reports it to follow mode (ADR 0835 activity signals).</summary>
public enum FollowUserActivity
{
    /// <summary>The user typed or otherwise edited a document of the window (the window reports its tabs' edits itself).</summary>
    Typing = 0,

    /// <summary>The user scrolled the editor or the preview of the window (the shell reports it).</summary>
    Scrolling,

    /// <summary>The user switched tabs in the window (the window reports selection changes follow did not make itself).</summary>
    TabSwitch,
}

/// <summary>A switch follow mode made (<see cref="FollowModeViewModel.Switched"/>).</summary>
/// <param name="Tab">The tab now selected in the window.</param>
/// <param name="Path">Its file.</param>
/// <param name="OpenedNewTab">True when follow opened the file in a new tab (q45): it has no change marks yet.</param>
public sealed record FollowSwitchedEventArgs(DocumentTabViewModel Tab, string Path, bool OpenedNewTab)
{
    /// <summary>
    /// True when the page should go to the first change mark of the outside write (ADR 0834) once it shows the document: the tab was
    /// already open and is <see cref="WatchMode.Live"/>, so the write was applied to it as a reload with marks. A Monitored tab, or one on hold (ADR 0872), was
    /// not reloaded (its notice is there, ADR 0838), so it has no new marks to go to.
    /// </summary>
    public bool GoToFirstChangeMark => !OpenedNewTab && Tab.EffectiveWatchMode == WatchMode.Live;
}

/// <summary>
/// Follow mode of one window (ADR 0835): while on, an outside write to a file under the folder shows that file in the window (an
/// open tab is selected; a file that is not open is opened in a new tab, owner decision q45), and the page is asked to go to the
/// first change mark. Off by default; turning it off stops at once and drops a pending switch.
/// </summary>
/// <remarks>
/// <para>Guards, all measured on <see cref="TimeProvider"/>:</para>
/// <list type="bullet">
/// <item>at most one switch per <see cref="MinSwitchInterval"/> (2 s);</item>
/// <item>no switch within <see cref="UserActivityHold"/> (3 s) of the user's activity in the window (<see cref="NoteUserActivity"/>);</item>
/// <item>a write the guards held back is not lost: when they allow, follow switches once, to the newest file written meanwhile;</item>
/// <item>never activates the window or takes the focus: the window's tab selection is the only thing that changes
/// (<see cref="IActivityFeedHost.SelectTabForFollow"/>, <see cref="IActivityFeedHost.OpenForFollowAsync"/>).</item>
/// </list>
/// <para>Watch modes (ADR 0838): a file whose tab is <see cref="WatchMode.Static"/> is never switched to (the user asked not to follow
/// it); a <see cref="WatchMode.Monitored"/> tab may be selected but follow never reloads it (its notice is there).</para>
/// <para>While the window's shown tab is on hold (ADR 0872) the user is reading it: nothing is switched to, and a write that came
/// meanwhile is dropped, so ending the hold shows that tab's own newest text and not another file.</para>
/// <para>Files open in another window are not switched to (that window's selection is the user's there). A file that is not open is
/// opened only when Folio knows its format (<see cref="FormatInfo.IsKnownExtension"/>) and it is not a log or an image, so an agent's build output, logs or images never
/// open tabs. UI thread only; the timer's callback is posted through <see cref="IUiDispatcher"/>.</para>
/// </remarks>
public sealed class FollowModeViewModel : ObservableObject, IDisposable
{
    /// <summary>At most one switch per this interval.</summary>
    public static readonly TimeSpan MinSwitchInterval = TimeSpan.FromSeconds(2);

    /// <summary>No switch within this long after the user's own activity in the window.</summary>
    public static readonly TimeSpan UserActivityHold = TimeSpan.FromSeconds(3);

    private readonly IActivityFeedHost _host;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private ITimer? _timer;
    private bool _isOn;
    private string? _pending;
    private DateTimeOffset? _lastSwitch;
    private DateTimeOffset? _lastUserActivity;
    private bool _switching;
    private int _generation;
    private string _announcement = string.Empty;
    private bool _disposed;
    private Task _idle = Task.CompletedTask;

    internal FollowModeViewModel(IActivityFeedHost host, IUiDispatcher dispatcher, TimeProvider time)
    {
        _host = host;
        _dispatcher = dispatcher;
        _time = time;
    }

    /// <summary>
    /// Raised after follow selected a tab. The page-side wiring (the panel task) turns <see cref="FollowSwitchedEventArgs.GoToFirstChangeMark"/>
    /// into the page's go-to-first-mark navigation; there is no host-to-page message for it on main yet (ADR 0835 addendum).
    /// </summary>
    public event EventHandler<FollowSwitchedEventArgs>? Switched;

    /// <summary>Raised with the text to announce (politely) after a switch; the same text is in <see cref="Announcement"/>.</summary>
    public event EventHandler<string>? Announced;

    /// <summary>Whether follow mode is on. Off by default. Turning it off drops a pending switch and stops one in flight.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value)
            {
                return;
            }

            _isOn = value;
            _generation++;
            if (!value)
            {
                _pending = null;
                DisarmTimer();
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasPendingSwitch));
        }
    }

    /// <summary>The last announcement ("Following: switched to a.md"), empty before the first switch.</summary>
    public string Announcement
    {
        get => _announcement;
        private set => SetProperty(ref _announcement, value);
    }

    /// <summary>True while a write is waiting for the guards.</summary>
    public bool HasPendingSwitch => _pending is not null;

    /// <summary>Completes when the last switch started has finished (tests: a file follow opens may load asynchronously).</summary>
    internal Task Idle => _idle;

    /// <summary>The file a held-back switch will show (tests).</summary>
    internal string? PendingPath => _pending;

    /// <summary>
    /// The user did something in this window: no switch for <see cref="UserActivityHold"/> from now. The window reports its tabs'
    /// edits and tab switches itself; the shell must report scrolling (editor and preview) and may report typing it sees first.
    /// </summary>
    public void NoteUserActivity(FollowUserActivity activity)
    {
        _ = activity; // every kind holds the same way; the kind documents the contract and the log
        _lastUserActivity = _time.GetUtcNow();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        _pending = null;
        DisarmTimer();
    }

    /// <summary>
    /// The feed saw an outside write (created, changed or renamed to) of <paramref name="fullPath"/>, a file the feed lists.
    /// Ignored while off.
    /// </summary>
    internal void OnOutsideWrite(string fullPath)
    {
        if (!_isOn || _disposed)
        {
            return;
        }

        _pending = fullPath; // the newest write wins
        OnPropertyChanged(nameof(HasPendingSwitch));
        TryRun();
    }

    /// <summary>Drops a pending switch (the folder closed).</summary>
    internal void Reset()
    {
        _pending = null;
        _generation++;
        DisarmTimer();
        OnPropertyChanged(nameof(HasPendingSwitch));
    }

    private DateTimeOffset AllowedAt()
    {
        DateTimeOffset allowed = DateTimeOffset.MinValue;
        if (_lastSwitch is { } switched)
        {
            allowed = switched + MinSwitchInterval;
        }

        if (_lastUserActivity is { } active && active + UserActivityHold > allowed)
        {
            allowed = active + UserActivityHold;
        }

        return allowed;
    }

    private void TryRun()
    {
        if (!_isOn || _disposed || _pending is null || _switching)
        {
            return;
        }

        if (_host.ActiveTab is { IsOnHold: true })
        {
            _pending = null;
            DisarmTimer();
            OnPropertyChanged(nameof(HasPendingSwitch));
            return;
        }

        DateTimeOffset now = _time.GetUtcNow();
        DateTimeOffset allowed = AllowedAt();
        if (now < allowed)
        {
            Arm(allowed - now);
            return;
        }

        DisarmTimer();
        string target = _pending;
        _pending = null;
        OnPropertyChanged(nameof(HasPendingSwitch));
        _idle = SwitchAsync(target, _generation);
    }

    private async Task SwitchAsync(string target, int generation)
    {
        DocumentTabViewModel? tab = _host.FindOpenTab(target);
        bool opened = false;
        if (tab is not null && !_host.IsInThisWindow(tab))
        {
            return; // shown in another window: that window's selection is not this one's to change
        }

        if (tab is { WatchMode: WatchMode.Static })
        {
            return; // a Static tab is never followed (ADR 0838)
        }

        if (tab is null)
        {
            // A log is written all the time (ADR 0874), images are written by the dozen (ADR 0875), and nobody asked to see them.
            if (!FormatInfo.IsKnownExtension(Path.GetFileName(target))
                || FormatInfo.FromPath(target).Kind is FormatKind.Log or FormatKind.Image or FormatKind.Svg)
            {
                return;
            }

            _switching = true;
            try
            {
                tab = await _host.OpenForFollowAsync(target).ConfigureAwait(true);
            }
            finally
            {
                _switching = false;
            }

            opened = tab is not null;
            if (tab is null || !_host.IsInThisWindow(tab))
            {
                TryRun(); // nothing to show; a write that came meanwhile may be
                return;
            }

            if (generation != _generation || !_isOn || _disposed)
            {
                return; // turned off (or the folder closed) while it opened: the tab stays, nothing is switched to
            }

            if (_host.ActiveTab is { IsOnHold: true })
            {
                return; // put on hold while it opened: the tab stays in the background
            }

            if (_time.GetUtcNow() < AllowedAt())
            {
                // The user did something while the file loaded: the switch waits for the guards (a newer write replaces it).
                _pending ??= target;
                OnPropertyChanged(nameof(HasPendingSwitch));
                TryRun();
                return;
            }
        }

        _lastSwitch = _time.GetUtcNow();
        if (!ReferenceEquals(_host.ActiveTab, tab))
        {
            _host.SelectTabForFollow(tab);
        }

        string name = Path.GetFileName(target);
        Announcement = opened ? $"Following: opened {name}" : $"Following: switched to {name}";
        Announced?.Invoke(this, Announcement);
        Switched?.Invoke(this, new FollowSwitchedEventArgs(tab, target, opened));
        TryRun(); // a write that arrived during the open is now held by the rate limit
    }

    private void Arm(TimeSpan due)
    {
        DisarmTimer();
        _timer = _time.CreateTimer(_ => _dispatcher.Post(OnTimer), null, due, Timeout.InfiniteTimeSpan);
    }

    private void OnTimer()
    {
        if (_timer is null)
        {
            return; // disarmed after the post
        }

        DisarmTimer();
        TryRun();
    }

    private void DisarmTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
