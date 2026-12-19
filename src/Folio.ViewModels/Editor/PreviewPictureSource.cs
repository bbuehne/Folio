using Folio.Core.Export;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Pictures of the page's formulas, diagrams, charts and maps for Copy as Rich Text (folio-u6y.6, ADR 0621 amendment),
/// implemented by the shell's web view: it captures the page as it is on screen, once, and cuts each block's box out of the
/// capture as a PNG within <see cref="BlockPictureLimits"/>. It never moves, resizes, activates or repaints anything the user
/// sees.
/// </summary>
public interface IPreviewPictureSource
{
    /// <summary>
    /// One PNG per box of <paramref name="request"/>, in order; null for a box that could not be cut (outside the capture, over
    /// the caps). Throws when the page could not be captured at all. Any thread.
    /// </summary>
    Task<IReadOnlyList<byte[]?>> CapturePicturesAsync(BlockPictureRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// The hidden capture surface for Copy as Rich Text (folio-5ct, ADR 0621 second amendment): it draws formulas, diagrams, charts
/// and maps again from their source, always in the light theme, somewhere the user never sees, and pictures them. Created on
/// demand by the shell and closed when idle; one copy at a time.
/// </summary>
public interface IBlockRenderSurface
{
    /// <summary>
    /// One picture per block of <paramref name="blocks"/>, in order, each with the size to paste it at; null for a block the
    /// surface could not draw or capture, or that the time (10 s per copy) did not reach. Throws only for cancellation by
    /// <paramref name="cancellationToken"/>. Any thread.
    /// </summary>
    /// <param name="blocks">What the editor page's preview drew each block from.</param>
    /// <param name="contentWidth">The preview's text column, CSS pixels at 100 % zoom; null when unknown.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    Task<IReadOnlyList<BlockPicture?>> RenderPicturesAsync(IReadOnlyList<CaptureBlockInput> blocks, double? contentWidth, CancellationToken cancellationToken);
}
