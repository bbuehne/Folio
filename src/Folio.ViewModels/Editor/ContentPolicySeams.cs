using Folio.Core.Bridge.Protocol;

namespace Folio.ViewModels.Editor;

/// <summary>
/// What a document's preview may load, as the web host enforces it (folio-7aq.5, ADR 0233, 0234).
/// </summary>
/// <param name="Folder">The document's folder, whose images the web host serves read-only at <paramref name="HostName"/>;
/// null for an untitled document or a folder that cannot be served.</param>
/// <param name="HostName"><c>doc-&lt;hash&gt;.folio.invalid</c> for <paramref name="Folder"/>, or null.</param>
/// <param name="RemoteAllowed">True when remote http(s) images may load.</param>
public sealed record PreviewContentPolicy(string? Folder, string? HostName, bool RemoteAllowed)
{
    /// <summary>Nothing allowed: no folder, no remote content.</summary>
    public static PreviewContentPolicy None { get; } = new(null, null, false);

    /// <summary>The page's view of it (<c>doc.open</c>, <c>content.policy</c>).</summary>
    public ContentPolicy ToWire() => new()
    {
        ResourceBase = HostName is null ? null : $"https://{HostName}/",
        RemoteAllowed = RemoteAllowed,
    };
}

/// <summary>
/// The web host side of a tab's content policy (implemented by the WPF editor view): the request filter that serves the
/// document folder's images and lets remote images through. <see cref="BridgeSession"/> applies a policy here before the
/// page learns it, so the page never asks for something the host still refuses.
/// </summary>
public interface IContentPolicyTarget
{
    /// <summary>Applies <paramref name="policy"/>; completes when the web host enforces it. Any thread.</summary>
    Task ApplyContentPolicyAsync(PreviewContentPolicy policy);
}

/// <summary>Opens a local file a preview link points to (ADR 0232), in Folio, next to the tab it was clicked in.</summary>
public interface IDocumentLinkOpener
{
    /// <summary>
    /// Opens <paramref name="path"/> (already resolved and validated by <see cref="Folio.Core.Preview.LinkResolver"/>) in
    /// the window of <paramref name="from"/>. Returns <see cref="LinkOpenOutcome.Document"/> when a tab shows it,
    /// <see cref="LinkOpenOutcome.NotFound"/> when there is no such file, <see cref="LinkOpenOutcome.Refused"/> when
    /// Folio would not open it (folder, binary, too large, unreadable). Shows its own messages. UI thread.
    /// </summary>
    Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path);

    /// <summary>
    /// As <see cref="OpenLinkedDocumentAsync(DocumentTabViewModel, string)"/>, and when the document that opens (or is
    /// activated) is Markdown, reveals the heading <paramref name="fragment"/> (the link's decoded <c>#fragment</c>) names (folio-dz3,
    /// ADR 0284). The default ignores the fragment, so an opener written before it keeps working.
    /// </summary>
    Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path, string? fragment) => OpenLinkedDocumentAsync(from, path);

    /// <summary>
    /// Opens (or activates) <paramref name="path"/> in the window of <paramref name="from"/> and returns its tab, so the caller can
    /// reveal a line in it: the LaTeX error panel's jump to an included file (folio-7kw.4). Null when it was not opened (missing,
    /// refused). The default opens it like a link and returns null, so an opener written before this keeps working. UI thread.
    /// </summary>
    async Task<DocumentTabViewModel?> OpenDocumentTabAsync(DocumentTabViewModel from, string path)
    {
        await OpenLinkedDocumentAsync(from, path).ConfigureAwait(true);
        return null;
    }
}
