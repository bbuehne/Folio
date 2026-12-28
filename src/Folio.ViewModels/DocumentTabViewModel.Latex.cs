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

    private (string Path, int Line)? _pendingShowInPdf;

    /// <summary>True for a saved LaTeX document: Show in PDF applies (folio-7kw.5).</summary>
    public bool CanShowInPdf => _format.Kind == Documents.FormatKind.LaTeX && _filePath is not null;

    /// <summary>
    /// Show in PDF (SyncTeX forward search, folio-7kw.5, ADR 0848): the PDF view scrolls to where the editor's caret line was typeset
    /// and highlights it. A tab in Raw switches to Split so the PDF is seen; when its PDF view does not exist yet, the search runs
    /// once that view has compiled the document. The caret line is the one the editor page last reported (throttled, ADR 0504).
    /// Returns false when the tab is not a saved LaTeX document.
    /// </summary>
    public bool ShowInPdf()
    {
        if (!CanShowInPdf || _filePath is not { } path)
        {
            return false;
        }

        int line = Math.Max(1, _viewState.CaretLine ?? 1);
        if (ViewMode == Documents.ViewMode.Raw)
        {
            ViewMode = Documents.ViewMode.Split;
        }

        if (LatexSession is { } session)
        {
            session.ShowInPdf(path, line);
        }
        else
        {
            _pendingShowInPdf = (path, line);
        }

        return true;
    }

    /// <summary>A Show in PDF asked before the PDF view existed, for the new view to do (once).</summary>
    internal (string Path, int Line)? TakePendingShowInPdf()
    {
        (string Path, int Line)? pending = _pendingShowInPdf;
        _pendingShowInPdf = null;
        return pending;
    }

    /// <summary>The compiled PDF for Export to PDF and Print, or why there is none (folio-06s.2, ADR 0830).</summary>
    internal Latex.LatexCompiledPdf GetCompiledPdf()
    {
        if (LatexSession is { } session)
        {
            return session.GetCompiledPdf();
        }

        if (PrintServicesLocator?.Invoke() is { CompilesLatex: false })
        {
            // No view will ever compile it here (ADR 0892): do not send the user to one.
            return Latex.LatexCompiledPdf.None("This version of Folio cannot compile LaTeX yet, so there is no PDF.");
        }

        return _filePath is null
            ? Latex.LatexCompiledPdf.None("Save this document as a .tex file so it can be compiled; there is no compiled PDF yet.")
            : Latex.LatexCompiledPdf.None("There is no compiled PDF yet. Show the document in the Rendered or Split view to compile it, then try again.");
    }
}
