using Xunit;

namespace Folio.UiTests;

public class LaunchSmokeTests
{
    private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public void App_launches_and_shows_main_window_titled_Folio()
    {
        using FolioApp app = FolioApp.Launch();

        var window = app.WaitForWindow("MainWindow", WindowTimeout);

        Assert.Equal("Folio", window.Title);
    }
}
