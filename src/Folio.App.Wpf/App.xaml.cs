using System.Windows;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

public partial class App : Application
{
    public App()
    {
        Controls.TemplatePartNames.Register(); // names for nameless buttons in the theme's templates (ADR 0815)
    }

    /// <summary>Fluent theme resources the shell's own XAML uses with DynamicResource (ADR 0071).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "ApplicationBackgroundBrush",
        "TextFillColorPrimaryBrush",
        "TextFillColorSecondaryBrush",
        "SolidBackgroundFillColorBaseBrush",
        "SolidBackgroundFillColorSecondaryBrush",
        "DividerStrokeColorDefaultBrush",
        "SubtleFillColorSecondaryBrush",
        "SubtleFillColorTertiaryBrush",
        "SystemFillColorCautionBackgroundBrush",
        "SystemFillColorCriticalBrush",
        "AccentFillColorDefaultBrush",
        "AccentButtonStyle",
    ];

    /// <summary>
    /// A missing key makes a DynamicResource silently fall back to nothing (an invisible border, default text colour),
    /// so they are checked once at startup and logged. The Fluent theme is experimental and its keys may change.
    /// </summary>
    internal void ReportMissingThemeResources(ILogger log)
    {
        string[] missing = [.. ThemeResourceKeys.Concat(Controls.ExternalChangeBanner.ThemeResourceKeys).Concat(Controls.FindInFilesPanel.ThemeResourceKeys).Concat(Controls.HistoryPanel.ThemeResourceKeys).Concat(Controls.CommentsPanel.ThemeResourceKeys).Concat(Controls.ActivityPanel.ThemeResourceKeys).Concat(Controls.InboxPanel.ThemeResourceKeys).Concat(Controls.ProblemsPanel.ThemeResourceKeys).Append("AccentTextFillColorPrimaryBrush").Distinct().Where(k => TryFindResource(k) is null)];
        if (missing.Length > 0)
        {
            log.LogWarning("Missing theme resources: {Keys}", string.Join(", ", missing));
        }
    }
}
