namespace Folio.ViewModels.Shell;

/// <summary>An image read from the clipboard, already encoded as a file.</summary>
/// <param name="Bytes">The encoded image (PNG unless the clipboard held another format Folio keeps as it is).</param>
/// <param name="Extension">File extension with the dot, for example <c>.png</c>.</param>
public sealed record ClipboardImage(byte[] Bytes, string Extension);

/// <summary>Rich text for the clipboard (Copy as Rich Text, folio-u6y.3, ADR 0620), every form ready to place.</summary>
/// <param name="CfHtml">The "HTML Format" block, UTF-8 bytes with its byte offsets (<c>Folio.Core.Export.CfHtml</c>); placed
/// as is.</param>
/// <param name="Rtf">The "Rich Text Format" document, or null to leave that format off.</param>
/// <param name="Text">The Unicode text, CRLF line ends.</param>
public sealed record ClipboardRichText(byte[] CfHtml, string? Rtf, string Text);

/// <summary>Text, rich text and image clipboard.</summary>
public interface IClipboard
{
    /// <summary>Replaces the clipboard content with <paramref name="text"/>.</summary>
    Task SetTextAsync(string text);

    /// <summary>
    /// Replaces the clipboard content with one data object holding, in this order of preference, the HTML format, RTF (when
    /// given) and Unicode text. Throws <see cref="IOException"/> when another program holds the clipboard.
    /// </summary>
    Task SetRichTextAsync(ClipboardRichText content);

    /// <summary>The clipboard text, or null when it holds no text.</summary>
    Task<string?> GetTextAsync();

    /// <summary>The clipboard image encoded as a file (paste-image, ADR 0244), or null when the clipboard holds none.</summary>
    Task<ClipboardImage?> GetImageAsync();
}
