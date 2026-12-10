using System.Windows;
using System.Windows.Controls;
using Folio.ViewModels.QuickOpen;

namespace Folio.App.Wpf.QuickOpen;

/// <summary>
/// Attached property that fills a <see cref="TextBlock"/> from a list of <see cref="TextSegment"/>: matched pieces are bold.
/// The view model decides what matched; this only draws it.
/// </summary>
internal static class HighlightedText
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.RegisterAttached(
        "Segments",
        typeof(IReadOnlyList<TextSegment>),
        typeof(HighlightedText),
        new PropertyMetadata(null, OnSegmentsChanged));

    public static IReadOnlyList<TextSegment>? GetSegments(DependencyObject element) =>
        (IReadOnlyList<TextSegment>?)element.GetValue(SegmentsProperty);

    public static void SetSegments(DependencyObject element, IReadOnlyList<TextSegment>? value) =>
        element.SetValue(SegmentsProperty, value);

    private static void OnSegmentsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            return;
        }

        block.Inlines.Clear();
        if (e.NewValue is not IReadOnlyList<TextSegment> segments)
        {
            return;
        }

        foreach (TextSegment segment in segments)
        {
            var run = new System.Windows.Documents.Run(segment.Text);
            if (segment.IsMatch)
            {
                run.FontWeight = FontWeights.Bold;
            }

            block.Inlines.Add(run);
        }
    }
}
