using Folio.Core.Help;

namespace Folio.ViewModels.Help;

/// <summary>
/// Shows the help documents that ship with Folio (folio-tdo: Help > User Guide, Help > Getting Started, and Getting Started
/// on the first run after Setup) with Folio's own Markdown renderer, in a normal tab. The tab shows Folio's read-only copy
/// in its cache folder (<see cref="HelpDocuments.Materialize"/>), never the shipped file, so the person cannot save over
/// the install's copy by accident; like the release notes (ADR 0822), it goes through the usual sanitizer and link handling.
/// </summary>
public sealed class HelpViewer
{
    private readonly HelpDocuments _documents;
    private readonly Func<string, Task> _openReadOnly;

    /// <param name="documents">The shipped documents and the writer of the copies shown.</param>
    /// <param name="openReadOnly">Opens a file path in a tab (the shell's normal open; the copy is read-only).</param>
    public HelpViewer(HelpDocuments documents, Func<string, Task> openReadOnly)
    {
        _documents = documents ?? throw new ArgumentNullException(nameof(documents));
        _openReadOnly = openReadOnly ?? throw new ArgumentNullException(nameof(openReadOnly));
    }

    /// <summary>The notice for a tab showing one of Folio's help documents (read-only on purpose).</summary>
    public const string ReadOnlyNotice = "This is Folio's own help. This copy is read-only; Folio rewrites it each time it shows it.";

    /// <summary>True when this build ships <paramref name="document"/>.</summary>
    public bool IsAvailable(HelpDocument document) => _documents.IsAvailable(document);

    /// <summary>True when <paramref name="path"/> is a help copy Folio wrote, whether opened now or restored with the session.</summary>
    public bool OwnsDocument(string? path) => _documents.IsHelpCopy(path);

    /// <summary>Opens <paramref name="document"/> in a tab. False when this build does not ship it or the copy could not be written.</summary>
    public async Task<bool> ShowAsync(HelpDocument document)
    {
        string? path = Prepare(document);
        if (path is null)
        {
            return false;
        }

        await _openReadOnly(path).ConfigureAwait(true);
        return true;
    }

    /// <summary>
    /// Writes the read-only copy of <paramref name="document"/> and returns its path, for a caller that opens it its own way
    /// (the first run puts it beside the window's documents: <see cref="AppViewModel.ShowFirstRunAsync"/>). Null when this
    /// build does not ship it or the copy could not be written.
    /// </summary>
    public string? Prepare(HelpDocument document) => _documents.Materialize(document);
}
