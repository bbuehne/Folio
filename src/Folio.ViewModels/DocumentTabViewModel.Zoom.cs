using Folio.Core.Settings;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels;

/// <summary>
/// Content zoom of a tab (folio-4x5.16, ADR 0734). One zoom per tab covers every view of it: the editor, the rendered Markdown
/// and CSV view, the diff view and the isolated HTML view. A tab either follows <c>editor.zoom</c> (<see cref="ContentZoom"/>
/// null) or has its own zoom, saved with the session in <see cref="TabViewState.Blobs"/> (<see cref="EditorViewStates.ZoomBlob"/>).
/// The editor page and the HTML view report their zoom changes here and follow <see cref="EffectiveZoom"/>.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private double _defaultZoom = 1.0;

    /// <summary>The tab's own content zoom, or null when it follows <see cref="DefaultZoom"/> (<c>editor.zoom</c>).</summary>
    public double? ContentZoom => EditorViewStates.ContentZoomOf(_viewState);

    /// <summary>
    /// The <c>editor.zoom</c> setting, kept up to date by the app for every tab (UI thread). A tab without its own zoom follows
    /// it; Reset Zoom goes back to it.
    /// </summary>
    public double DefaultZoom
    {
        get => _defaultZoom;
        set
        {
            double next = ZoomLevels.Normalize(value);
            if (ZoomLevels.Same(next, _defaultZoom))
            {
                return;
            }

            double before = EffectiveZoom;
            _defaultZoom = next;
            OnPropertyChanged(nameof(DefaultZoom));
            if (ContentZoom is { } own && ZoomLevels.Same(own, next))
            {
                SetContentZoom(null); // the tab's own zoom is now the default: it follows the setting from here on
                return;
            }

            RaiseZoomChanged(before);
        }
    }

    /// <summary>The zoom every view of the tab shows: its own zoom, else <see cref="DefaultZoom"/>.</summary>
    public double EffectiveZoom => ContentZoom ?? _defaultZoom;

    /// <summary>The zoom for the status bar, for example "150%".</summary>
    public string ZoomDisplay => ZoomLevels.Percent(EffectiveZoom);

    /// <summary>True when the views are not at 100% (the status bar shows the zoom then).</summary>
    public bool IsZoomed => !ZoomLevels.Same(EffectiveZoom, 1.0);

    /// <summary>
    /// Sets the tab's own zoom (normalized to 0.25..5), or null to follow <see cref="DefaultZoom"/>. A zoom equal to the default
    /// is stored as null, so the tab follows later changes of the setting. Updates <see cref="ViewState"/> (saved with the
    /// session). UI thread.
    /// </summary>
    public void SetContentZoom(double? zoom)
    {
        double? own = zoom is { } z && !ZoomLevels.Same(ZoomLevels.Normalize(z), _defaultZoom) ? ZoomLevels.Normalize(z) : null;
        if (Nullable.Equals(own, ContentZoom))
        {
            return;
        }

        ViewState = EditorViewStates.WithContentZoom(_viewState, own);
    }

    /// <summary>View &gt; Zoom In: the next zoom step (Ctrl+=).</summary>
    public void ZoomIn() => SetContentZoom(ZoomLevels.StepIn(EffectiveZoom));

    /// <summary>View &gt; Zoom Out: the step below (Ctrl+-).</summary>
    public void ZoomOut() => SetContentZoom(ZoomLevels.StepOut(EffectiveZoom));

    /// <summary>View &gt; Reset Zoom: back to <c>editor.zoom</c> (Ctrl+0).</summary>
    public void ResetZoom() => SetContentZoom(null);

    /// <summary>
    /// Sessions saved before ADR 0734 have no zoom entry: the editor page's saved zoom becomes the tab's own zoom when it differs
    /// from the setting. Called once by session restore, after <see cref="ViewState"/> and <see cref="DefaultZoom"/> are set.
    /// </summary>
    internal void AdoptPageZoomFromOlderSession()
    {
        if (!_viewState.Blobs.ContainsKey(EditorViewStates.ZoomBlob) && EditorViewStates.PageZoomOf(_viewState) is { } page)
        {
            SetContentZoom(page);
        }
    }

    /// <summary>Raises the zoom properties that changed since the effective zoom was <paramref name="effectiveBefore"/>.</summary>
    private void RaiseZoomChanged(double effectiveBefore)
    {
        OnPropertyChanged(nameof(ContentZoom));
        if (!ZoomLevels.Same(effectiveBefore, EffectiveZoom))
        {
            OnPropertyChanged(nameof(EffectiveZoom));
            OnPropertyChanged(nameof(ZoomDisplay));
            OnPropertyChanged(nameof(IsZoomed));
        }
    }
}
