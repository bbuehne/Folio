using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Snap;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The settings window remembers its size and position (folio-5vt, ADR 0081 amendment). Driven only through UI Automation
/// (TransformPattern), in no-activate mode with a private data directory (FolioApp.Launch). Positions are compared in the
/// UI Automation coordinate space on both sides, so the DPI of the machine does not matter; resizes go through
/// WindowSizing, which asks for DIPs per-monitor DPI aware (folio-npm: an unaware Resize clamps to twice-scaled minimums).
/// </summary>
public class SettingsWindowPlacementTests
{
    private const int Tolerance = 3;

    public SettingsWindowPlacementTests()
    {
        Environment.SetEnvironmentVariable("FOLIO_NO_ACTIVATE", "1");
        Environment.SetEnvironmentVariable(Folio.Core.CommandLine.TestMonitor.EnvironmentVariable, FolioApp.TestMonitorValue);
    }

    [Fact]
    public void Resizing_and_moving_the_settings_window_is_remembered_when_it_is_closed_and_opened_again()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();

        Window settings = SettingsWindowTests.OpenSettings(app, main);
        System.Drawing.Rectangle start = settings.BoundingRectangle;
        Assert.True(settings.Patterns.Transform.Pattern.CanResize.Value && settings.Patterns.Transform.Pattern.CanMove.Value);

        WindowSizing.ResizeInDips(settings, start.Width - 120, start.Height - 80);
        settings.Patterns.Transform.Pattern.Move(start.X + 40, start.Y + 30);
        Assert.True(Retry.WhileFalse(() => Differs(settings.BoundingRectangle, start), FolioApp.Timeout).Result, "the window did not move or resize");
        System.Drawing.Rectangle changed = settings.BoundingRectangle;

        settings.Close();
        Assert.True(Retry.WhileTrue(() => TryFind(app, main) is not null, FolioApp.Timeout).Result, "the settings window did not close");

        Window again = SettingsWindowTests.OpenSettings(app, main);
        AssertSame(changed, again.BoundingRectangle);
    }

    [Fact]
    public void The_placement_survives_a_restart_and_a_narrow_size_shows_the_page_picker()
    {
        using var workspace = new TestWorkspace();
        System.Drawing.Rectangle narrow;
        using (FolioApp app = FolioApp.Launch(workspace.Args()))
        {
            Window main = app.WaitForWindow();
            Window settings = SettingsWindowTests.OpenSettings(app, main);
            Assert.False(FolioApp.HasVisibleChild(settings, "Settings_PagePicker"), "the wide layout uses the page list");

            System.Drawing.Rectangle start = settings.BoundingRectangle;
            WindowSizing.ResizeInDips(settings, 600, start.Height); // DIPs: under SettingsLayout.NarrowWidth, above MinWidth
            Assert.True(
                Retry.WhileFalse(() => FolioApp.HasVisibleChild(settings, "Settings_PagePicker"), FolioApp.Timeout).Result,
                $"a narrow window should show the page picker (asked for 600 DIP wide from {start}; the window is {settings.BoundingRectangle})");
            narrow = settings.BoundingRectangle;

            settings.Close();
            Assert.True(Retry.WhileTrue(() => TryFind(app, main) is not null, FolioApp.Timeout).Result);
            main.Close(); // the last window: the app exits
            Assert.True(Retry.WhileFalse(() => app.Application.HasExited, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result);
        }

        using FolioApp second = FolioApp.Launch(workspace.Args());
        Window secondMain = second.WaitForWindow();
        Window restored = SettingsWindowTests.OpenSettings(second, secondMain);

        Assert.InRange(restored.BoundingRectangle.Width, narrow.Width - Tolerance, narrow.Width + Tolerance);
        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasVisibleChild(restored, "Settings_PagePicker"), FolioApp.Timeout).Result,
            "the restored narrow window should show the page picker");
    }

    private static Window? TryFind(FolioApp app, Window main) =>
        main.ModalWindows.FirstOrDefault(w => w.AutomationId == "SettingsWindow")
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "SettingsWindow");

    private static bool Differs(System.Drawing.Rectangle a, System.Drawing.Rectangle b) =>
        Math.Abs(a.X - b.X) > Tolerance || Math.Abs(a.Y - b.Y) > Tolerance
        || Math.Abs(a.Width - b.Width) > Tolerance || Math.Abs(a.Height - b.Height) > Tolerance;

    private static void AssertSame(System.Drawing.Rectangle expected, System.Drawing.Rectangle actual)
    {
        Assert.InRange(actual.X, expected.X - Tolerance, expected.X + Tolerance);
        Assert.InRange(actual.Y, expected.Y - Tolerance, expected.Y + Tolerance);
        Assert.InRange(actual.Width, expected.Width - Tolerance, expected.Width + Tolerance);
        Assert.InRange(actual.Height, expected.Height - Tolerance, expected.Height + Tolerance);
    }
}
