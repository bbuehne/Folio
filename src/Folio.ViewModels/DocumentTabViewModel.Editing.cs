using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Search;

namespace Folio.ViewModels;

/// <summary>The view of a tab the Edit menu acts on (folio-tdo, ADR 0851).</summary>
public enum EditView
{
    /// <summary>The editor page: Monaco, or the rendered Markdown / CSV view inside it (the page says which in its edit state).</summary>
    Page = 0,

    /// <summary>An HTML document's isolated rendered view (no bridge, ADR 0400): Copy and Select All only, done by the host.</summary>
    HtmlView,

    /// <summary>A LaTeX document's PDF view: no Edit command (it has no copy or selection path yet).</summary>
    PdfView,
}

/// <summary>Edit > Undo, Redo, Cut, Copy, Paste and Select All on the tab (folio-tdo, ADR 0851).</summary>
public sealed partial class DocumentTabViewModel
{
    private EditorEditState? _pageEditState;

    /// <summary>
    /// What the editor page last said the Edit commands can do (<c>view.state.edit</c>); null without a page, before it showed the
    /// document, or from a page older than M9 (then the commands that need it are off).
    /// </summary>
    public EditorEditState? PageEditState => _pageEditState;

    /// <summary>The page reported its edit state, or went away (null). <see cref="Editor.BridgeSession"/>, UI thread.</summary>
    internal void NotePageEditState(EditorEditState? state)
    {
        if (Equals(state, _pageEditState))
        {
            return;
        }

        _pageEditState = state;
        OnPropertyChanged(nameof(PageEditState));
    }

    /// <summary>
    /// The view the Edit menu acts on: for a document with an isolated rendered view (HTML, LaTeX) that view in Rendered mode, the
    /// editor in Raw mode, and in Split the pane the keyboard was in last (as Find, ADR 0824); every other document's views are in
    /// the editor page, which knows its own pane.
    /// </summary>
    public EditView EditView
    {
        get
        {
            if (!_format.HasIsolatedRenderedView)
            {
                return EditView.Page;
            }

            FindPane pane = _viewMode switch
            {
                Documents.ViewMode.Raw => FindPane.Editor,
                Documents.ViewMode.Rendered => FindPane.Preview,
                _ => _lastKeyboardPane ?? FindPane.Editor,
            };
            if (pane == FindPane.Editor)
            {
                return EditView.Page;
            }

            return _format.Kind == FormatKind.Html ? EditView.HtmlView : EditView.PdfView;
        }
    }

    /// <summary>
    /// Whether <paramref name="command"/> can run on this tab now. In the editor: Copy and Select All always, Cut and Paste unless the
    /// document is read-only, Undo and Redo when the editor has something to undo or redo. In a rendered view (the page's, or an
    /// HTML document's isolated one): Copy (with a selection, as far as the page can tell) and Select All only. Nothing in the PDF view.
    /// </summary>
    public bool CanRunEdit(EditCommand command)
    {
        if (!IsText)
        {
            return false;
        }

        switch (EditView)
        {
            case EditView.HtmlView:
                return command is EditCommand.Copy or EditCommand.SelectAll && HtmlView is not null;
            case EditView.PdfView:
                return false;
        }

        if (PageLink is null || _pageEditState is not { } state)
        {
            return false;
        }

        if (state.Pane == EditPane.Preview)
        {
            return command switch
            {
                EditCommand.Copy => state.HasSelection,
                EditCommand.SelectAll => true,
                _ => false,
            };
        }

        bool readOnly = IsReadOnly || state.ReadOnly;
        return command switch
        {
            EditCommand.Undo => state.CanUndo && !readOnly,
            EditCommand.Redo => state.CanRedo && !readOnly,
            EditCommand.Cut or EditCommand.Paste => !readOnly,
            _ => true, // Copy (a line with no selection, as Monaco) and Select All
        };
    }

    /// <summary>
    /// Runs <paramref name="command"/> on the view <see cref="CanRunEdit"/> looked at. The editor page's commands go over the bridge
    /// (<see cref="Editor.BridgeSession.RunEditAsync"/>); the HTML view copies with Copy as Rich Text and selects through the host's
    /// fixed script in an isolated world (ADR 0623): the page never gets a bridge. Does nothing for a command that cannot run.
    /// </summary>
    public async Task RunEditAsync(EditCommand command, CancellationToken cancellationToken = default)
    {
        if (!CanRunEdit(command))
        {
            return;
        }

        switch (EditView)
        {
            case EditView.HtmlView:
                if (command == EditCommand.Copy)
                {
                    await CopyRichTextAsync(quietWhenNothingSelected: true, cancellationToken).ConfigureAwait(true);
                }
                else if (HtmlView is { } view)
                {
                    await view.SelectAllAsync(cancellationToken).ConfigureAwait(true);
                }

                return;
            case EditView.Page when PageLink is { } page:
                await page.RunEditAsync(command, cancellationToken).ConfigureAwait(true);
                return;
        }
    }
}
