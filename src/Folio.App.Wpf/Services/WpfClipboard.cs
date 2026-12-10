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
