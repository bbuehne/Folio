using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Folio.App.Wpf.Automation;

/// <summary>
/// A web surface (a hosted WebView2: Monaco editor, preview, diff) as seen by the automation channel (ADR 0112).
/// The WebView2 hosting code implements this per WebView2 and registers it with
/// <see cref="AutomationSurfaces.Register"/> when the control is created, disposing the registration when it goes
/// away. Until anything registers, a window counts as rendered once WPF has rendered it.
/// All members are called on the UI thread.
/// </summary>
internal interface IAutomationSurface
{
    /// <summary>The WPF element that hosts the surface. Only surfaces whose element is visible are waited on and
    /// captured; its bounds place <see cref="CaptureAsync"/> output inside the window capture.</summary>
    FrameworkElement Element { get; }

    /// <summary>
    /// Completes when the page reports render-complete for its newest render (ARCHITECTURE 10.1): the document element
    /// carries <c>data-folio-render-state="complete"</c> for the current <c>data-folio-render-seq</c>, signalled to the
    /// host by <c>view.ready</c> / <c>render.completed</c> or read with a script. A superseded seq never completes it.
    /// Must not use fixed sleeps; must observe <paramref name="cancellationToken"/> (cancelled at the timeout).
    /// </summary>
    Task WaitForRenderCompleteAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The surface's own pixels, at device pixels (for WebView2: <c>CoreWebView2.CapturePreviewAsync</c> as PNG,
    /// decoded), or null to rely on the window capture alone. Needed because PrintWindow can return the WebView2's
    /// last presented frame, which right after a navigation can still be blank (ADR 0111).
    /// </summary>
    Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken);
}

/// <summary>Per-window registry of <see cref="IAutomationSurface"/>s. UI thread only.</summary>
internal static class AutomationSurfaces
{
    private static readonly ConditionalWeakTable<Window, List<IAutomationSurface>> Surfaces = [];

    /// <summary>Registers <paramref name="surface"/> under the window that currently contains its element. Dispose the
    /// result when the surface is destroyed or moves to another window (then register again there).</summary>
    public static IDisposable Register(Window window, IAutomationSurface surface)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(surface);
        List<IAutomationSurface> list = Surfaces.GetOrCreateValue(window);
        list.Add(surface);
        return new Registration(list, surface);
    }

    /// <summary>The registered surfaces of <paramref name="window"/> whose element is currently visible.</summary>
    public static IReadOnlyList<IAutomationSurface> VisibleIn(Window window) =>
        Surfaces.TryGetValue(window, out List<IAutomationSurface>? list)
            ? [.. list.Where(s => s.Element.IsVisible)]
            : [];

    private sealed class Registration(List<IAutomationSurface> list, IAutomationSurface surface) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                list.Remove(surface);
            }
        }
    }
}
