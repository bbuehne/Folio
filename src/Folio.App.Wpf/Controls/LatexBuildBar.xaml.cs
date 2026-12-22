using System.Windows.Controls;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The bars above a LaTeX tab's PDF view (folio-7kw.4, ADR 0203). DataContext: <c>LatexPreviewSession</c>. A change of state
/// (asked, downloading, failed, declined, compiling, compiled) is announced through a polite UI Automation live region: each
/// message text is a <see cref="LiveAnnounce"/> text, and the download bar, whose text is a progress that changes many times
/// a second, is a <see cref="Region"/> announced once when it appears (folio-927.1).
/// </summary>
public partial class LatexBuildBar : UserControl
{
    /// <summary>Theme brushes the bars use (checked in every Fluent theme by the tests).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "SystemFillColorCautionBackgroundBrush", "TextFillColorSecondaryBrush",
    ];

    public LatexBuildBar()
    {
        InitializeComponent();
    }
}
