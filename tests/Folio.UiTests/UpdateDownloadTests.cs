using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The update download bar against the real Folio.exe (folio-4x5.7, ADR 0826), with the simulated updater
/// (<c>FOLIO_TEST_UPDATE_OFFER</c>, honoured only with the temporary data folder): no network, nothing installed. Check for
/// Updates offers 9.9.9; Install When Folio Closes starts the simulated download, which holds at 37%; the bar shows the
/// percent as RangeValue and Cancel; Cancel ends it with "nothing was installed", Dismiss hides it, and the command is enabled
/// again. UI Automation patterns only (Invoke, RangeValue), no-activate mode (FolioApp.Launch).
/// </summary>
public class UpdateDownloadTests
{
    private const string OfferVariable = Folio.Core.Updates.SimulatedUpdate.OfferVariable;
    private const string HoldAtVariable = Folio.Core.Updates.SimulatedUpdate.HoldAtVariable;

    private static Window WaitForDialog(FolioApp app, Window owner) =>
        Retry.WhileNull(
            () => owner.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog")
                  ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "ShellDialog"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(200)).Result
        ?? throw new TimeoutException("The update dialog did not appear.");

    [Fact]
    public void A_download_shows_progress_and_Cancel_stops_it_without_installing_anything()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "updates": { "checkOnStartup": false } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args(), new Dictionary<string, string>
        {
            [OfferVariable] = "9.9.9",
            [HoldAtVariable] = "37",
        });
        Window main = app.WaitForWindow();
        Assert.True(FolioApp.TryRegion(main, "UpdateDownloadBar") is null or { IsOffscreen: true }); // collapsed while idle (the banner peers stay in the tree, off screen)

        FolioApp.InvokeMenu(main, "Menu_File", "app.checkForUpdates");
        Window offer = WaitForDialog(app, main);
        Assert.Contains("9.9.9", FolioApp.Find(offer, "DialogMessage").Name, StringComparison.Ordinal);
        FolioApp.Find(offer, "Choice_installOnClose").AsButton().Invoke();

        AutomationElement bar = FolioApp.WaitForRegion(main, "UpdateDownloadBar");
        Assert.StartsWith("Downloading Folio 9.9.9", bar.Name, StringComparison.Ordinal);
        AutomationElement progress = FolioApp.Find(bar, "UpdateDownload_Progress");
        Assert.Equal("Update download progress", progress.Name);
        Assert.True(
            Retry.WhileFalse(() => progress.Patterns.RangeValue.Pattern.Value.Value >= 37, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "the progress bar must reach the simulated hold point (37%)");
        Assert.Equal(100, progress.Patterns.RangeValue.Pattern.Maximum.Value);

        Button cancel = FolioApp.Find(bar, "UpdateDownload_Cancel").AsButton();
        Assert.Equal("Cancel download", cancel.Name);
        Assert.True(cancel.Properties.IsKeyboardFocusable.Value);
        cancel.Invoke();

        Assert.True(
            Retry.WhileFalse(() => FolioApp.TryRegion(main, "UpdateDownloadBar")?.Name.StartsWith("Update download cancelled", StringComparison.Ordinal) == true,
                FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "the bar must say the download was cancelled");
        FolioApp.Find(FolioApp.WaitForRegion(main, "UpdateDownloadBar"), "UpdateDownload_Dismiss").AsButton().Invoke();
        Assert.True(
            Retry.WhileFalse(() => FolioApp.TryRegion(main, "UpdateDownloadBar") is null or { IsOffscreen: true }, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            "Dismiss must hide the bar");

        // Folio is still running and can check again: the offer comes back.
        FolioApp.InvokeMenu(main, "Menu_File", "app.checkForUpdates");
        Window again = WaitForDialog(app, main);
        FolioApp.Find(again, "Choice_notNow").AsButton().Invoke();
        Assert.Single(app.Application.GetAllTopLevelWindows(app.Automation), w => w.AutomationId == "MainWindow");
    }
}
