namespace Folio.ViewModels.Shell;

/// <summary>Text clipboard. HTML and image formats (ARCHITECTURE 2) are added when a feature needs them.</summary>
public interface IClipboard
{
    /// <summary>Replaces the clipboard content with <paramref name="text"/>.</summary>
    Task SetTextAsync(string text);

    /// <summary>The clipboard text, or null when it holds no text.</summary>
    Task<string?> GetTextAsync();
}
