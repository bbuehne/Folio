namespace Folio.ViewModels;

/// <summary>The LaTeX build status of a <c>.tex</c> tab in the status bar (folio-7kw.4, ADR 0203).</summary>
public sealed partial class DocumentTabViewModel
{
    private string _latexStatusDisplay = string.Empty;

    /// <summary>
    /// The LaTeX build status for the status bar: "LaTeX: compiling…", "LaTeX: 2 errors", "LaTeX: not built (Tectonic not downloaded)",
    /// or empty. Kept by the tab's <see cref="Latex.LatexPreviewSession"/>; seen in every view mode, so a tab in Raw still says why
    /// there is no PDF.
    /// </summary>
    public string LatexStatusDisplay => _latexStatusDisplay;

    internal void SetLatexStatus(string text)
    {
        SetProperty(ref _latexStatusDisplay, text ?? string.Empty, nameof(LatexStatusDisplay));
    }
}
