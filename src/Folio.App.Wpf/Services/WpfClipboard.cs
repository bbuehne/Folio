using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary><see cref="IClipboard"/> over <see cref="Clipboard"/>. Must be called on the UI (STA) thread.</summary>
internal sealed class WpfClipboard : IClipboard
{
    /// <summary>The registered clipboard format most image tools (browsers, Snipping Tool, Paint) add next to the bitmap; it keeps alpha.</summary>
    private const string PngFormat = "PNG";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public Task SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // SetDataObject with copy=true keeps the text after Folio exits; it retries internally when another
        // process holds the clipboard open, and throws COMException (CLIPBRD_E_CANT_OPEN) if that persists.
        Clipboard.SetDataObject(text, copy: true);
        return Task.CompletedTask;
    }

    /// <summary>
    /// One <see cref="DataObject"/> with "HTML Format" (the CF_HTML bytes as a stream, so they are placed exactly as built,
    /// offsets intact), "Rich Text Format" (ASCII: the writers escape everything else) and Unicode text; kept after Folio exits.
    /// Programs pick the richest format they read: Word and Outlook the HTML, a WPF RichTextBox or WordPad the RTF (WPF pastes
    /// XAML, RTF and text only), Notepad the text.
    /// </summary>
    public Task SetRichTextAsync(ClipboardRichText content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var data = new DataObject();
        data.SetData(DataFormats.Html, new MemoryStream(content.CfHtml, writable: false), autoConvert: false);
        if (content.Rtf is { } rtf)
        {
            data.SetData(DataFormats.Rtf, rtf, autoConvert: false);
        }

        data.SetData(DataFormats.UnicodeText, content.Text, autoConvert: true);
        try
        {
            Clipboard.SetDataObject(data, copy: true);
        }
        catch (ExternalException e)
        {
            // CLIPBRD_E_CANT_OPEN after WPF's own retries: another program holds the clipboard.
            throw new IOException("Another program is using the clipboard.", e);
        }

        return Task.CompletedTask;
    }

    public Task<string?> GetTextAsync()
    {
        try
        {
            return Task.FromResult(Clipboard.ContainsText() ? Clipboard.GetText() : null);
        }
        catch (COMException)
        {
            // Another process holds the clipboard; report "no text" rather than failing the command.
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>
    /// The clipboard's own PNG when it has one (original bytes, alpha kept), otherwise the bitmap re-encoded as PNG.
    /// Null when there is no image or another process holds the clipboard.
    /// </summary>
    public Task<ClipboardImage?> GetImageAsync()
    {
        try
        {
            return Task.FromResult(ReadImage());
        }
        catch (COMException)
        {
            return Task.FromResult<ClipboardImage?>(null);
        }
    }

    private static ClipboardImage? ReadImage()
    {
        if (Clipboard.ContainsData(PngFormat) && Clipboard.GetData(PngFormat) is MemoryStream stream)
        {
            byte[] bytes = stream.ToArray();
            if (bytes.AsSpan().StartsWith(PngSignature))
            {
                return new ClipboardImage(bytes, ".png");
            }
        }

        if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } bitmap)
        {
            return null;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return new ClipboardImage(output.ToArray(), ".png");
    }
}
