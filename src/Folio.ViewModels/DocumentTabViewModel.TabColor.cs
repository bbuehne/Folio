using System.ComponentModel;
using Folio.Core.TabColors;
using Folio.ViewModels.TabColors;

namespace Folio.ViewModels;

/// <summary>
/// Tab colors (folio-7s4, ADR 0823). A file tab's color comes from the rules by path in the app's <see cref="TabColorService"/>: the
/// rule on the file itself, else the deepest folder rule containing it. An untitled tab has no path, so it keeps a color of its own
/// (<see cref="OwnColor"/>, saved with the session); when it is first saved, that color becomes a rule on the new file.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private TabColor? _ownColor;
    private TabColorResolution _colorResolution = TabColorResolution.None;
    private TabColorService? _colorService;

    /// <summary>
    /// The untitled tab's own color, or null. Always null for a file tab, whose color is a rule by path (the Tab Color dialog).
    /// </summary>
    /// <exception cref="InvalidOperationException">Set to a color on a file tab.</exception>
    public TabColor? OwnColor
    {
        get => _ownColor;
        set
        {
            if (value is not null && _filePath is not null)
            {
                throw new InvalidOperationException("A file tab's color is a rule on its path; set it with the Tab Color dialog.");
            }

            if (SetProperty(ref _ownColor, value))
            {
                RefreshColor();
            }
        }
    }

    /// <summary>The color the tab shows after precedence, and where it comes from.</summary>
    public TabColorResolution ColorResolution => _colorResolution;

    /// <summary>The color the tab shows, or null. The shell draws it as a stripe.</summary>
    public TabColor? EffectiveColor => _colorResolution.Color;

    /// <summary>
    /// The color in words ("Color: Blue, from folder C:\docs"), or null without a color: the tab's UI Automation item status and
    /// part of its tooltip, so the color is never told by color alone.
    /// </summary>
    public string? ColorDescription => _colorResolution.Description;

    /// <summary>The tooltip of the tab: <see cref="TabToolTip"/>, then the color description on its own line when there is one.</summary>
    public string TabHoverText => ColorDescription is { } color ? $"{TabToolTip}{Environment.NewLine}{color}" : TabToolTip;

    /// <summary>The app's rules; set by the window that holds the tab. Null for a lone tab (only an untitled tab's own color applies).</summary>
    internal TabColorService? ColorService
    {
        get => _colorService;
        set
        {
            if (!ReferenceEquals(_colorService, value))
            {
                _colorService = value;
                RefreshColor();
            }
        }
    }

    /// <summary>Opens the Tab Color dialog for this tab; set by the window that holds it. Null for a lone tab.</summary>
    internal Action<DocumentTabViewModel>? ColorDialogOpener { get; set; }

    /// <summary>True when <see cref="ShowColorDialog"/> can open the Tab Color dialog (the tab is in a window of an app with the dialog).</summary>
    public bool CanShowColorDialog => ColorDialogOpener is not null;

    /// <summary>Opens the Tab Color dialog for this tab (its context menu's "Tab Color…"). Does nothing for a lone tab.</summary>
    public void ShowColorDialog() => ColorDialogOpener?.Invoke(this);

    /// <summary>Re-resolves the color (the rules, the file or the own color changed) and raises the changed properties.</summary>
    internal void RefreshColor()
    {
        TabColorResolution next = _colorService?.Resolve(_ownColor, _filePath) ?? TabColorRules.Resolve(_ownColor, _filePath, []);
        if (next == _colorResolution)
        {
            return;
        }

        _colorResolution = next;
        OnPropertyChanged(nameof(ColorResolution));
        OnPropertyChanged(nameof(EffectiveColor));
        OnPropertyChanged(nameof(ColorDescription));
        OnPropertyChanged(nameof(TabHoverText));
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(FilePath))
        {
            AdoptOwnColorAsFileRule();
            RefreshColor(); // Save As, a rename the tab follows: the rules that apply depend on the path
            if (_followEndChoice is null)
            {
                base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(FollowEnd))); // the default follows the type (ADR 0846)
            }
        }
        else if (e.PropertyName == nameof(TabToolTip))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(TabHoverText)));
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(TabAccessibleDescription)));
        }
    }

    // An untitled tab was saved: its own color becomes a rule on the new file, so it keeps showing it (and across restarts).
    private void AdoptOwnColorAsFileRule()
    {
        if (_ownColor is not { } color || _filePath is null)
        {
            return;
        }

        _colorService?.Store.SetRule(_filePath, color);
        _ownColor = null;
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(OwnColor)));
    }
}
