using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The insertion indicator of a tab drag (ADR 0140): a 2 DIP accent bar between two tabs of a
/// <see cref="DocumentTabControl"/>, where the dragged tab will land. Hit-test invisible.
/// </summary>
internal sealed class TabInsertionAdorner : Adorner
{
    private const double BarWidth = 2;
    private Rect _bar = Rect.Empty;

    public TabInsertionAdorner(UIElement adornedElement)
        : base(adornedElement)
    {
        IsHitTestVisible = false;
    }

    /// <summary>The bar's bounds in the adorned element's coordinates (empty: nothing drawn).</summary>
    public Rect Bar => _bar;

    /// <summary>Puts the bar at <paramref name="x"/>, from <paramref name="top"/> for <paramref name="height"/> (DIPs, adorned element coordinates).</summary>
    public void Place(double x, double top, double height)
    {
        Rect next = new(x - (BarWidth / 2), top, BarWidth, Math.Max(0, height));
        if (next != _bar)
        {
            _bar = next;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_bar.IsEmpty)
        {
            return;
        }

        Brush brush = TryFindResource("AccentFillColorDefaultBrush") as Brush ?? SystemColors.HighlightBrush;
        drawingContext.DrawRectangle(brush, null, _bar);
    }
}
