using System.Runtime.InteropServices;
using System.Windows;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary><see cref="IClipboard"/> over <see cref="Clipboard"/>. Must be called on the UI (STA) thread.</summary>
internal sealed class WpfClipboard : IClipboard
{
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
}
