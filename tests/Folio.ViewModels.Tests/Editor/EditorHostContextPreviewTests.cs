using Xunit;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>The preview size threshold reaches the page through the editor settings (folio-7aq.14, ADR 0215).</summary>
public sealed class EditorHostContextPreviewTests
{
    private static readonly ThemeInfo Theme = new() { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false };

    [Fact]
    public void The_page_settings_carry_largeFile_previewThresholdBytes()
    {
        Assert.Equal(5L * 1024 * 1024, EditorHostContext.MapSettings(FolioSettings.Defaults).PreviewThresholdBytes);
        FolioSettings custom = FolioSettings.Defaults with { LargeFile = FolioSettings.Defaults.LargeFile with { PreviewThresholdBytes = 123_456 } };
        Assert.Equal(123_456L, EditorHostContext.MapSettings(custom).PreviewThresholdBytes);
    }

    [Fact]
    public void Changing_the_threshold_raises_SettingsChanged_so_settings_changed_is_sent()
    {
        var context = new EditorHostContext(Theme, FolioSettings.Defaults, new CommandRegistry(), "en-US");
        int raised = 0;
        context.SettingsChanged += (_, _) => raised++;
        context.UpdateSettings(FolioSettings.Defaults);
        Assert.Equal(0, raised);
        context.UpdateSettings(FolioSettings.Defaults with { LargeFile = FolioSettings.Defaults.LargeFile with { PreviewThresholdBytes = 1024 * 1024 } });
        Assert.Equal(1, raised);
        Assert.Equal(1024L * 1024, context.Settings.PreviewThresholdBytes);
        Assert.Equal(1024L * 1024, context.CreateHelloResult().Settings.PreviewThresholdBytes);
    }
}
