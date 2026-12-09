using Xunit;

namespace Folio.UiTests;

public class LaunchSmokeTests
{
    [Fact]
    public void App_launches_and_shows_main_window_titled_Folio()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());

        var window = app.WaitForWindow();

        Assert.Equal("Folio", window.Title);
        Assert.NotNull(window.FindFirstDescendant(cf => cf.ByAutomationId("EmptyState")));
    }
}
