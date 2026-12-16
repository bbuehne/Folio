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

    /// <summary>
    /// The PDF view session of this tab while it lives (created when the tab first shows the PDF, ADR 0203): where Export to PDF
    /// and Print take the compiled PDF from (folio-06s.2, ADR 0830). Null before the PDF was first shown.
    /// </summary>
    internal Latex.LatexPreviewSession? LatexSession { get; private set; }

    internal void AttachLatexSession(Latex.LatexPreviewSession session) => LatexSession = session;

    internal void DetachLatexSession(Latex.LatexPreviewSession session)
    {
        if (ReferenceEquals(LatexSession, session))
        {
            LatexSession = null;
        }
    }

    /// <summary>The compiled PDF for Export to PDF and Print, or why there is none (folio-06s.2, ADR 0830).</summary>
    internal Latex.LatexCompiledPdf GetCompiledPdf()
    {
        if (LatexSession is { } session)
        {
            return session.GetCompiledPdf();
        }

        return _filePath is null
            ? Latex.LatexCompiledPdf.None("Save this document as a .tex file so it can be compiled; there is no compiled PDF yet.")
            : Latex.LatexCompiledPdf.None("There is no compiled PDF yet. Show the document in the Rendered or Split view to compile it, then try again.");
    }
}
