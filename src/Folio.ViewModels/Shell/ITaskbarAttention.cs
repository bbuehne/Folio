namespace Folio.ViewModels.Shell;

/// <summary>
/// Draws the person's eye to Folio's taskbar button (ADR 0844 amendment: a Claude session asks to connect). Contract: <b>never
/// activates, restores, raises or focuses a window</b>, and plays no sound. On Windows: <c>FlashWindowEx</c> with
/// <c>FLASHW_TRAY | FLASHW_TIMERNOFG</c> on the most recently active Folio window, which flashes its taskbar button until that
/// window comes to the foreground by the person's own doing.
/// </summary>
public interface ITaskbarAttention
{
    /// <summary>Starts flashing the taskbar button (until the window is brought to the foreground, or <see cref="Stop"/>).</summary>
    void Flash();

    /// <summary>Stops flashing (nothing waits any more).</summary>
    void Stop();
}
