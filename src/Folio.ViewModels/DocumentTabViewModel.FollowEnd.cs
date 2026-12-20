using CommunityToolkit.Mvvm.Input;

namespace Folio.ViewModels;

/// <summary>
/// Follow end (ADR 0846): while on, the editor keeps the end of a growing file in view when outside writes add to it, unless
/// the user scrolled away from the end (it follows again once they return to it). On by default for <c>.log</c> files, off for
/// everything else; the user's choice is per tab for as long as the tab is open (not saved with the session).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private bool? _followEndChoice;
    private RelayCommand? _toggleFollowEndCommand;

    /// <summary>True while the editor follows the end of the file (the user's choice, else the default for the file's type).</summary>
    public bool FollowEnd => _followEndChoice ?? FollowsEndByDefault(_filePath);

    /// <summary>Turns <see cref="FollowEnd"/> on or off for this tab (Changes menu, palette).</summary>
    public IRelayCommand ToggleFollowEndCommand => _toggleFollowEndCommand ??= new RelayCommand(() => SetFollowEnd(!FollowEnd));

    /// <summary>The default for a path: on for <c>.log</c> files (case-insensitive), off otherwise and for untitled tabs.</summary>
    public static bool FollowsEndByDefault(string? path) =>
        path is not null && string.Equals(Path.GetExtension(path), ".log", StringComparison.OrdinalIgnoreCase);

    /// <summary>Sets <see cref="FollowEnd"/> as the user's choice for this tab.</summary>
    public void SetFollowEnd(bool value)
    {
        bool before = FollowEnd;
        _followEndChoice = value;
        if (before != value)
        {
            OnPropertyChanged(nameof(FollowEnd));
        }
    }
}
