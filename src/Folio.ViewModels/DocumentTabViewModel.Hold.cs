using Folio.Core.Changes;

namespace Folio.ViewModels;

/// <summary>
/// Hold updates (ADR 0872): while on, a <see cref="WatchMode.Live"/> tab keeps the text it shows although the file changes on disk.
/// It is not a mode of its own: the change state machine, the HTML view and Follow changes are given
/// <see cref="EffectiveWatchMode"/>, which is <see cref="WatchMode.Monitored"/> meanwhile, so every rule about unsaved edits,
/// saving, deletion and history is the one that mode already has. Temporary: not saved with the session, and choosing a watch mode
/// ends it.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private bool _isOnHold;

    /// <summary>True while the tab keeps the shown text and lets newer versions wait.</summary>
    public bool IsOnHold => _isOnHold;

    /// <summary>
    /// Whether Hold updates applies: the tab is <see cref="WatchMode.Live"/> and has a file. Monitored and Static tabs never change
    /// the shown text by themselves, so there is nothing to hold.
    /// </summary>
    public bool CanHoldUpdates => _watchMode == WatchMode.Live && _filePath is not null;

    /// <summary>The mode the tab's file is followed in now: <see cref="WatchMode.Monitored"/> while on hold, else <see cref="WatchMode"/>.</summary>
    public WatchMode EffectiveWatchMode => _isOnHold ? WatchMode.Monitored : _watchMode;

    /// <summary>
    /// Turns the hold on (ignored when <see cref="CanHoldUpdates"/> is false) or off. Off loads the newest version at once with the
    /// usual change marks, unless there are unsaved edits: then the "changed on disk" notice stays.
    /// </summary>
    public void SetHold(bool value)
    {
        if (_isOnHold == value || (value && !CanHoldUpdates))
        {
            return;
        }

        _isOnHold = value;
        OnHoldChanged();
    }

    private void OnHoldChanged()
    {
        OnPropertyChanged(nameof(IsOnHold));
        OnPropertyChanged(nameof(EffectiveWatchMode)); // the change view model and the HTML view follow this one
        OnWatchProblemChanged(); // the words for the mode
    }
}
