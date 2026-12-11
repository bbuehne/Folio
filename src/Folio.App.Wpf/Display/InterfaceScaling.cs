using System.Windows;
using System.Windows.Media;

namespace Folio.App.Wpf.Display;

/// <summary>
/// Draws Folio's own windows at the interface scale (folio-4x5.16, ADR 0734): a <see cref="ScaleTransform"/> is the
/// <see cref="FrameworkElement.LayoutTransform"/> of every Folio window's content, so menus, tabs, the sidebar, the status bar,
/// banners, panels and dialogs are laid out and rendered at that size (vector text and icons stay crisp; this is not a bitmap
/// stretch). Popups (submenus, context menus, tool tips) take the scale of the element they open from. UI Automation reports
/// the scaled bounds, so tests and screen readers keep finding the controls. The editor page and the isolated HTML view are
/// WebView2 child windows: they get the scaled bounds, and their content follows the content zoom instead.
/// <para>A window of a fixed size (Settings, Quick Open, the command palette) also grows by the scale, limited to the work
/// area; the main window keeps the size the user gave it.</para>
/// <para>Each window gets its own transform (a WPF object belongs to the thread that made it); <see cref="SetScale"/> updates
/// every attached window on its own thread. Any thread.</para>
/// </summary>
internal static class InterfaceScaling
{
    private static readonly Lock Gate = new();
    private static readonly List<WeakReference<Window>> Attached = [];
    private static readonly DependencyProperty BaseSizeProperty =
        DependencyProperty.RegisterAttached("BaseSize", typeof(BaseSize), typeof(InterfaceScaling));

    private static double _scale = 1.0;

    /// <summary>The scale windows are drawn at now.</summary>
    public static double Scale => Volatile.Read(ref _scale);

    /// <summary>
    /// Draws <paramref name="window"/> at the interface scale, now and after every change. Call on the window's thread after
    /// its content is set. <paramref name="scaleSize"/>: also grow its fixed width, height and their limits (dialogs).
    /// </summary>
    public static void Attach(Window window, bool scaleSize)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (scaleSize)
        {
            window.SetValue(BaseSizeProperty, new BaseSize(window.Width, window.Height, window.MinWidth, window.MinHeight, window.MaxWidth, window.MaxHeight));
        }

        Apply(window, Scale);
        var reference = new WeakReference<Window>(window);
        lock (Gate)
        {
            Attached.Add(reference);
        }

        window.Closed += (_, _) =>
        {
            lock (Gate)
            {
                Attached.RemoveAll(r => ReferenceEquals(r, reference) || !r.TryGetTarget(out _));
            }
        };
    }

    /// <summary>Sets the interface scale (1.0 to 3.0) for every attached window, each on its own thread.</summary>
    public static void SetScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The interface scale must be a positive number.");
        }

        if (Interlocked.Exchange(ref _scale, scale) == scale)
        {
            return;
        }

        Window[] windows;
        lock (Gate)
        {
            Attached.RemoveAll(r => !r.TryGetTarget(out _));
            windows = [.. Attached.Select(r => r.TryGetTarget(out Window? w) ? w : null).OfType<Window>()];
        }

        foreach (Window window in windows)
        {
            if (window.Dispatcher.CheckAccess())
            {
                Apply(window, scale);
            }
            else if (!window.Dispatcher.HasShutdownStarted)
            {
                window.Dispatcher.BeginInvoke(() => Apply(window, Scale));
            }
        }
    }

    /// <summary>The scale <paramref name="window"/>'s content is drawn at (tests). The window's thread.</summary>
    internal static double ScaleOf(Window window) =>
        window.Content is FrameworkElement { LayoutTransform: ScaleTransform transform } ? transform.ScaleX : 1.0;

    private static void Apply(Window window, double scale)
    {
        if (window.Content is FrameworkElement root)
        {
            if (root.LayoutTransform is ScaleTransform transform && !transform.IsFrozen)
            {
                transform.ScaleX = scale;
                transform.ScaleY = scale;
            }
            else
            {
                root.LayoutTransform = new ScaleTransform(scale, scale);
            }
        }

        if (window.GetValue(BaseSizeProperty) is not BaseSize size)
        {
            return;
        }

        Rect work = SystemParameters.WorkArea;
        window.MinWidth = Fit(size.MinWidth, work.Width);
        window.MinHeight = Fit(size.MinHeight, work.Height);
        window.MaxWidth = double.IsPositiveInfinity(size.MaxWidth) ? size.MaxWidth : Fit(size.MaxWidth, work.Width);
        window.MaxHeight = double.IsPositiveInfinity(size.MaxHeight) ? size.MaxHeight : Fit(size.MaxHeight, work.Height);
        if (!double.IsNaN(size.Width) && window.SizeToContent is SizeToContent.Manual or SizeToContent.Height)
        {
            window.Width = Fit(size.Width, work.Width);
        }

        if (!double.IsNaN(size.Height) && window.SizeToContent is SizeToContent.Manual or SizeToContent.Width)
        {
            window.Height = Fit(size.Height, work.Height);
        }

        // Grows by the scale but never past 95% of the work area (and never below the designed size).
        double Fit(double value, double limit) => Math.Min(value * scale, Math.Max(value, limit * 0.95));
    }

    private sealed record BaseSize(double Width, double Height, double MinWidth, double MinHeight, double MaxWidth, double MaxHeight);
}
