using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Logging;
using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The isolated HTML view's side of Copy as Rich Text (folio-u6y.8, ADR 0623), implemented by the WPF view. It runs Folio's fixed
/// script (<see cref="UserContentScripts.ReadSelection"/>) in the view and returns the JSON it evaluated to, or null when the view
/// has no page now (not created, loading, closed). Nothing is passed into the page; the page gets no channel to the host.
/// </summary>
public interface IHtmlViewSelection
{
    /// <summary>The JSON of the script's answer, untrusted; null when there is no page to ask. Call on any thread.</summary>
    Task<string?> ReadSelectionJsonAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Edit > Select All (folio-tdo, ADR 0851): runs Folio's fixed script <see cref="UserContentScripts.SelectAll"/> in the view, the same
    /// way as <see cref="ReadSelectionJsonAsync"/>. True when it ran; false when there is no page to ask. Call on any thread.
    /// </summary>
    Task<bool> SelectAllAsync(CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>Copy as Rich Text of <see cref="HtmlPreviewSession"/> (folio-u6y.8, ADR 0623).</summary>
public sealed partial class HtmlPreviewSession
{
    /// <summary>How long the view may take to answer before the copy is given up (a page stuck in a loop holds nothing).</summary>
    public static readonly TimeSpan SelectionReadTimeout = TimeSpan.FromSeconds(10);

    private IHtmlViewSelection? _selection;

    [GeneratedRegex("\\r\\n|\\r|\\n", RegexOptions.CultureInvariant)]
    private static partial Regex LineBreak();

    /// <summary>The view that reads its selection, or null to detach (UI thread).</summary>
    public void AttachSelectionReader(IHtmlViewSelection? reader) => _selection = reader;

    /// <summary>
    /// Edit > Select All in the rendered view (folio-tdo, ADR 0851), UI thread: everything the page shows is selected, or the text of
    /// its focused field. False when there is no rendered view or page now. Never throws for a page that is gone or does not answer.
    /// </summary>
    public async Task<bool> SelectAllAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _tab.ViewMode == TabViewMode.Raw || State.DocumentUri is null || _selection is not { } view)
        {
            return false;
        }

        try
        {
            return await view.SelectAllAsync(cancellationToken).WaitAsync(SelectionReadTimeout, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("HTML view of {Title}: Select All was not answered in time", _tab.Title);
            return false;
        }
    }

    /// <summary>
    /// Copies what is selected in the rendered view (UI thread). The view answers with the selection's HTML (untrusted), which
    /// Core cleans (<see cref="HtmlSelectionCleaner"/>: no script, handlers, styles, frames, forms or remote fetch) and builds into
    /// CF_HTML, RTF and text with the images decided by the view's own rules (<see cref="RichClipboard"/>). A selection in a text
    /// field is copied as plain text, as a browser does. Never throws for a page that is gone or a busy clipboard.
    /// </summary>
    public async Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken = default)
    {
        HtmlViewState state = State;
        if (_disposed || _tab.ViewMode == TabViewMode.Raw || state.DocumentUri is null)
        {
            return new RichCopyAttempt(RichCopyOutcome.NothingSelected);
        }

        if (_selection is not { } reader)
        {
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The rendered view is not ready yet. Try again when the document is shown.");
        }

        if (_context.Clipboard is not { } clipboard)
        {
            return new RichCopyAttempt(RichCopyOutcome.Failed, "Folio has no clipboard to write to.");
        }

        string? json;
        try
        {
            json = await reader.ReadSelectionJsonAsync(cancellationToken).WaitAsync(SelectionReadTimeout, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("HTML view of {Title}: the selection was not read in time", _tab.Title);
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The rendered view took too long to answer.");
        }

        if (json is null)
        {
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The rendered view is not ready yet. Try again when the document is shown.");
        }

        HtmlSelectionRead read = HtmlSelectionRead.Parse(json);
        switch (read.Kind)
        {
            case HtmlSelectionKind.None:
                return new RichCopyAttempt(RichCopyOutcome.NothingSelected);
            case HtmlSelectionKind.TooLarge:
                return new RichCopyAttempt(RichCopyOutcome.Failed, "The selection is too large to copy (over 8 million characters).");
            case HtmlSelectionKind.Invalid:
                _log.LogWarning("HTML view of {Title}: the selection answer was not understood", _tab.Title);
                return new RichCopyAttempt(RichCopyOutcome.Failed, "The rendered view did not give its selection.");
            case HtmlSelectionKind.Field:
                return await PlaceAsync(() => clipboard.SetTextAsync(LineBreak().Replace(read.Value, "\r\n")), null).ConfigureAwait(true);
        }

        var sources = new RichClipboardSources(state.Folder, state.Host, state.RemoteAllowed, UserContent: true);
        Uri? sourceUrl = _tab.FilePath is { } path && Path.IsPathFullyQualified(path) ? new Uri(path) : null;
        string nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        Uri documentUri = state.DocumentUri;
        bool scripts = state.ScriptsEnabled;
        RichClipboardContent? content;
        try
        {
            content = await Task.Run(
                async () =>
                {
                    ClipboardRichSelectionResult cleaned = HtmlSelectionCleaner.Clean(read.Value, documentUri, nonce, scripts);
                    return cleaned.Empty ? null : await RichClipboard.BuildAsync(cleaned, sources, sourceUrl, cancellationToken).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(true);
        }
        catch (ArgumentException e)
        {
            _log.LogWarning("Copy as rich text of {Title}: the selection was refused: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The selection could not be prepared for the clipboard.");
        }

        if (content is null)
        {
            return new RichCopyAttempt(RichCopyOutcome.NothingSelected);
        }

        foreach (string problem in content.Problems)
        {
            _log.LogInformation("Copy as rich text of {Title}: {Problem}", _tab.Title, LogPrivacy.ReasonOf(problem));
        }

        return await PlaceAsync(() => clipboard.SetRichTextAsync(new ClipboardRichText(content.CfHtml, content.Rtf, content.Text)), content).ConfigureAwait(true);
    }

    private async Task<RichCopyAttempt> PlaceAsync(Func<Task> write, RichClipboardContent? content)
    {
        try
        {
            await write().ConfigureAwait(true);
        }
        catch (IOException e)
        {
            _log.LogWarning("Copy from the HTML view of {Title}: the clipboard could not be written: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, $"The clipboard could not be written: {e.Message}");
        }

        _log.LogInformation("Copied the selection of the HTML view of {Title} ({Form})", _tab.Title, content is null ? "plain text of a field" : $"{content.CfHtml.Length} bytes of HTML");
        return new RichCopyAttempt(RichCopyOutcome.Copied, null, content);
    }
}
