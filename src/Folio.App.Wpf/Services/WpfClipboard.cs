using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using Folio.Core.Clipboard;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IClipboard"/> for the shell. Writes go through WPF's <see cref="Clipboard"/>; reads go through Win32 with a
/// bounded retry (<see cref="ClipboardRetry"/>, folio-9om, ADR 0812). Call on the UI thread: the retry's waits are
/// asynchronous, so they do not freeze it.
/// </summary>
internal sealed class WpfClipboard : IClipboard
{
    /// <summary>The registered clipboard format most image tools (browsers, Snipping Tool, Paint) add next to the bitmap; it keeps alpha.</summary>
    private const string PngFormat = "PNG";

    private readonly ClipboardRetryOptions _retry;
    private readonly TimeProvider _time;

    public WpfClipboard(ClipboardRetryOptions? retry = null, TimeProvider? time = null)
    {
        _retry = retry ?? ClipboardRetryOptions.Default;
        _time = time ?? TimeProvider.System;
    }

    public Task SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            // SetDataObject with copy=true keeps the text after Folio exits; WPF retries the OLE set and flush (10 times,
            // 100 ms apart) when another process holds the clipboard open, and fails only if that persists. A write that
            // fails throws (the command reports it), so it is never silent; see ADR 0812.
            Clipboard.SetDataObject(text, copy: true);
        }
        catch (ExternalException e)
        {
            throw new IOException("Another program is using the clipboard.", e);
        }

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

    public async Task<string?> GetTextAsync()
    {
        ClipboardReadResult<string> result = await ClipboardRetry.RunAsync(ReadText, _retry, _time).ConfigureAwait(true);
        return Unwrap(result);
    }

    /// <summary>
    /// The clipboard's own PNG when it has one (original bytes, alpha kept), otherwise the bitmap (CF_DIB) re-encoded as PNG.
    /// Null when there is no image; <see cref="ClipboardUnavailableException"/> when the clipboard cannot be read.
    /// </summary>
    public async Task<ClipboardImage?> GetImageAsync()
    {
        ClipboardReadResult<RawImage> result = await ClipboardRetry.RunAsync(ReadRawImage, _retry, _time).ConfigureAwait(true);
        if (Unwrap(result) is not { } raw)
        {
            return null;
        }

        if (raw.IsPng)
        {
            return new ClipboardImage(PngBlock.TrimToEnd(raw.Bytes), ".png");
        }

        try
        {
            return new ClipboardImage(DibToPng(raw.Bytes), ".png");
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or FileFormatException or ArgumentException or COMException)
        {
            throw new ClipboardUnavailableException("The image on the clipboard could not be read.", e);
        }
    }

    private static T? Unwrap<T>(ClipboardReadResult<T> result) => result.Status switch
    {
        ClipboardReadStatus.Read => result.Value,
        _ => throw new ClipboardUnavailableException(result.Status == ClipboardReadStatus.Busy, result.HResult, result.Attempts, result.Elapsed),
    };

    private static ClipboardAttempt<string> ReadText() => Win32ClipboardReader.Open(() =>
    {
        if (!Win32ClipboardReader.Has(Win32ClipboardReader.UnicodeText))
        {
            return ClipboardAttempt<string>.Success(null);
        }

        ClipboardAttempt<byte[]> bytes = Win32ClipboardReader.ReadBytes(Win32ClipboardReader.UnicodeText);
        if (!bytes.Succeeded)
        {
            return ClipboardAttempt<string>.Failure(bytes.HResult);
        }

        string text = Encoding.Unicode.GetString(bytes.Value!);
        int end = text.IndexOf('\0', StringComparison.Ordinal);
        return ClipboardAttempt<string>.Success(end < 0 ? text : text[..end]);
    });

    /// <summary>Copies the PNG block, else the CF_DIB block, while the clipboard is open; decoding happens after it is closed.</summary>
    private static ClipboardAttempt<RawImage> ReadRawImage()
    {
        uint png = Win32ClipboardReader.RegisterFormat(PngFormat);
        return Win32ClipboardReader.Open(() =>
        {
            if (Win32ClipboardReader.Has(png))
            {
                ClipboardAttempt<byte[]> bytes = Win32ClipboardReader.ReadBytes(png);
                if (!bytes.Succeeded)
                {
                    return ClipboardAttempt<RawImage>.Failure(bytes.HResult);
                }

                if (PngBlock.HasSignature(bytes.Value!))
                {
                    return ClipboardAttempt<RawImage>.Success(new RawImage(bytes.Value!, IsPng: true));
                }
            }

            if (!Win32ClipboardReader.Has(Win32ClipboardReader.Dib))
            {
                return ClipboardAttempt<RawImage>.Success(null);
            }

            ClipboardAttempt<byte[]> dib = Win32ClipboardReader.ReadBytes(Win32ClipboardReader.Dib);
            return dib.Succeeded ? ClipboardAttempt<RawImage>.Success(new RawImage(dib.Value!, IsPng: false)) : ClipboardAttempt<RawImage>.Failure(dib.HResult);
        });
    }

    /// <summary>A CF_DIB block re-encoded as a PNG file (internal for tests).</summary>
    internal static byte[] DibToPng(byte[] dib)
    {
        using var bmp = new MemoryStream(DibFile.ToBmpFile(dib), writable: false);
        var decoder = new BmpBitmapDecoder(bmp, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(decoder.Frames[0]));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    /// <summary>Image bytes copied off the clipboard: a PNG file, or a CF_DIB block.</summary>
    private sealed record RawImage(byte[] Bytes, bool IsPng);
}
