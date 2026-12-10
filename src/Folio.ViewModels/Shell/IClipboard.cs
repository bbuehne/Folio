namespace Folio.ViewModels.Shell;

/// <summary>An image read from the clipboard, already encoded as a file.</summary>
/// <param name="Bytes">The encoded image (PNG unless the clipboard held another format Folio keeps as it is).</param>
/// <param name="Extension">File extension with the dot, for example <c>.png</c>.</param>
public sealed record ClipboardImage(byte[] Bytes, string Extension);

/// <summary>Text and image clipboard. The HTML format (ARCHITECTURE 2) is added when a feature needs it.</summary>
public interface IClipboard
{
    /// <summary>Replaces the clipboard content with <paramref name="text"/>.</summary>
    Task SetTextAsync(string text);

    /// <summary>The clipboard text, or null when it holds no text.</summary>
    Task<string?> GetTextAsync();

    /// <summary>The clipboard image encoded as a file (paste-image, ADR 0244), or null when the clipboard holds none.</summary>
    Task<ClipboardImage?> GetImageAsync();
}
