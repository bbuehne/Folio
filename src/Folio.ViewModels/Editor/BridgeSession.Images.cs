using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Preview;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Image files in the editor page (folio-d64.9, ADR 0875): <c>image.show</c> says what the page shows, because the document itself has no
/// text. The page loads the file through the document folder's host, which serves only images; Folio never decodes one.
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>What the page was told last for the document it has open.</summary>
    private ImageShowPayload? _sentImage;

    /// <summary>
    /// Tells the page what to show when that is not what it was told last: after the document opened, was read again or moved, and after
    /// the content policy changed. UI thread.
    /// </summary>
    private void SendImage()
    {
        if (_disposed || !_documentOpen || _tab.Document is not { IsText: false, Disk: { } disk } document)
        {
            return;
        }

        if (!string.Equals(CurrentContentPolicy().Folder, _policy?.Folder, StringComparison.Ordinal))
        {
            return; // moved: the policy of the new folder is on its way, and sends this when it is there
        }

        ImageShowPayload payload = DescribeImage(DocId, _tab.Title, disk, document.Image, (_policy ?? PreviewContentPolicy.None).ToWire().ResourceBase);
        if (payload != _sentImage)
        {
            _sentImage = payload;
            Send(BridgeMessages.ImageShow, payload);
        }
    }

    /// <summary>What to show of an image file; no address when it must not or cannot be loaded.</summary>
    internal static ImageShowPayload DescribeImage(string docId, string name, DiskState disk, ImageInfo? image, string? resourceBase)
    {
        ImageProblem? problem = disk.Length > DocumentFolderFiles.MaxFileBytes ? ImageProblem.TooLarge
            : image is null ? ImageProblem.Unreadable
            : image.Pixels > RasterImage.MaxPixels ? ImageProblem.TooManyPixels
            : resourceBase is null ? ImageProblem.NotServed
            : null;
        return new ImageShowPayload
        {
            DocId = docId,
            Name = name,
            // The hash makes a rewritten file another address, so the page loads it again; the host does not look at it.
            Url = problem is null ? $"{resourceBase}{Uri.EscapeDataString(Path.GetFileName(disk.Path))}?v={disk.Sha256}" : null,
            Format = image?.Format switch
            {
                null => null,
                ImageFormat.Png => "PNG",
                ImageFormat.Jpeg => "JPEG",
                ImageFormat.Gif => "GIF",
                _ => "WebP",
            },
            Width = image?.Width,
            Height = image?.Height,
            Bytes = disk.Length,
            MaxBytes = DocumentFolderFiles.MaxFileBytes,
            Complete = image is { IsComplete: true },
            Problem = problem,
        };
    }
}
