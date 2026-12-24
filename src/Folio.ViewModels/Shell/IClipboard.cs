using Folio.Core;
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
    /// <summary>
    /// Replaces the clipboard content with <paramref name="text"/>; it stays there after Folio exits. Throws
    /// <see cref="ClipboardUnavailableException"/> when the clipboard could not be written (held by another program past the
    /// retry budget, or another failure); waiting for a held clipboard does not block the calling thread (folio-264).
    /// </summary>
    Task SetTextAsync(string text);

    /// <summary>
    /// Replaces the clipboard content with, in this order of preference, the HTML format, RTF (when given) and Unicode text;
    /// they stay there after Folio exits. Throws <see cref="ClipboardUnavailableException"/> (an <see cref="IOException"/>)
    /// when the clipboard could not be written, as <see cref="SetTextAsync"/>.
    /// </summary>
    Task SetRichTextAsync(ClipboardRichText content);

    /// <summary>
    /// The clipboard text, or null when it holds no text. Throws <see cref="ClipboardUnavailableException"/> when the clipboard
    /// could not be read (held by another program past the retry budget, or another failure): never "no text" for that.
    /// </summary>
    Task<string?> GetTextAsync();

    /// <summary>
    /// The clipboard image encoded as a file (paste-image, ADR 0244), or null when the clipboard holds none. Throws
    /// <see cref="ClipboardUnavailableException"/> when the clipboard could not be read: never "no image" for that (ADR 0812).
    /// </summary>
    Task<ClipboardImage?> GetImageAsync();
}

/// <summary>
/// The clipboard could not be read (folio-9om) or written (folio-264), ADR 0812. <see cref="Exception.HResult"/> holds the
/// last failure code; the message is written for the user.
/// </summary>
public sealed class ClipboardUnavailableException : IOException
{
    /// <summary>Creates the exception for a read that ended busy or failed.</summary>
    /// <param name="busy">True when another program held the clipboard for the whole retry budget.</param>
    /// <param name="hresult">The last attempt's HRESULT.</param>
    /// <param name="attempts">How many attempts were made.</param>
    /// <param name="elapsed">How long the attempts took.</param>
    public ClipboardUnavailableException(bool busy, int hresult, int attempts, TimeSpan elapsed)
        : this(busy, hresult, attempts, elapsed, writing: false)
    {
    }

    /// <summary>Creates the exception for a read or a write that ended busy or failed.</summary>
    /// <param name="busy">True when another program held the clipboard for the whole retry budget.</param>
    /// <param name="hresult">The last attempt's HRESULT.</param>
    /// <param name="attempts">How many attempts were made.</param>
    /// <param name="elapsed">How long the attempts took.</param>
    /// <param name="writing">True for a write (the message says "written"), false for a read.</param>
    public ClipboardUnavailableException(bool busy, int hresult, int attempts, TimeSpan elapsed, bool writing)
        : base(busy
            ? $"Another program is using the clipboard{(SystemWords.SystemName == "Windows" ? " (often Windows clipboard history, for a moment after each copy)" : "")}. Try again."
            : $"The clipboard could not be {(writing ? "written" : "read")} (error 0x{hresult:X8}).")
    {
        Busy = busy;
        HResult = hresult;
        Attempts = attempts;
        Elapsed = elapsed;
    }

    /// <inheritdoc />
    public ClipboardUnavailableException()
        : this(busy: true, unchecked((int)0x800401D0), 0, TimeSpan.Zero)
    {
    }

    /// <inheritdoc />
    public ClipboardUnavailableException(string message)
        : base(message)
    {
    }

    /// <inheritdoc />
    public ClipboardUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
        HResult = innerException?.HResult ?? HResult;
    }

    /// <summary>True when another program held the clipboard for the whole retry budget; false for any other failure.</summary>
    public bool Busy { get; }

    /// <summary>How many attempts were made.</summary>
    public int Attempts { get; }

    /// <summary>How long the attempts took.</summary>
    public TimeSpan Elapsed { get; }
}
