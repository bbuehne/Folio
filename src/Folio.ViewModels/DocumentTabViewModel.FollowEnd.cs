using CommunityToolkit.Mvvm.Input;
using Folio.ViewModels.Documents;

namespace Folio.ViewModels;

/// <summary>
/// Follow end (ADR 0846): while on, the editor and the log view (ADR 0874) keep the end of a growing file in view when outside writes add to it, unless
/// the user scrolled away from the end (it follows again once they return to it). On by default for logs (<c>.log</c>,
/// <c>.jsonl</c>, <c>.ndjson</c>), off for everything else; the user's choice is per tab for as long as the tab is open (not saved with the session).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private bool? _followEndChoice;
    private RelayCommand? _toggleFollowEndCommand;

    /// <summary>True while the editor follows the end of the file (the user's choice, else the default for the file's type).</summary>
    public bool FollowEnd => _followEndChoice ?? FollowsEndByDefault(_filePath);

    /// <summary>Turns <see cref="FollowEnd"/> on or off for this tab (Changes menu, palette).</summary>
    public IRelayCommand ToggleFollowEndCommand => _toggleFollowEndCommand ??= new RelayCommand(() => SetFollowEnd(!FollowEnd));

    /// <summary>The default for a path: on for logs (<c>.log</c>, <c>.jsonl</c>, <c>.ndjson</c>), off otherwise and for untitled tabs.</summary>
    public static bool FollowsEndByDefault(string? path) =>
        FormatInfo.FromPath(path).Kind == FormatKind.Log;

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
