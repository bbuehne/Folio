using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Updates;
using Folio.Core.Updates;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The update download bar (folio-4x5.7, ADR 0826), loaded without showing a window: collapsed while idle, the progress bar
/// exposes the percent as UI Automation RangeValue, Cancel is named, focusable and offered only while downloading, the outcome
/// has Dismiss, the bar is a named polite live-region pane announced on state changes only; and the simulated updater of the
/// UI tests is honoured only with an overridden data folder.
/// </summary>
public sealed class UpdateDownloadBarTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Dictionary<string, FrameworkElement> Index(DependencyObject root)
    {
        var found = new Dictionary<string, FrameworkElement>();
        void Walk(DependencyObject node)
        {
            if (node is FrameworkElement element && AutomationProperties.GetAutomationId(element) is { Length: > 0 } id)
            {
                found.TryAdd(id, element);
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d)
                {
                    Walk(d);
                }
            }
        }

        Walk(root);
        return found;
    }

    private static void Pump() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_bar_brushes_exist_in_every_Fluent_theme(string theme)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without an Application
        Sta.Run(() =>
        {
            var fluent = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
            };
            string[] missing = [.. UpdateDownloadBar.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public void The_bar_follows_the_download_with_range_value_progress_cancel_and_dismiss()
    {
        Sta.Run(() =>
        {
            var model = new UpdateDownloadViewModel(new InlineDispatcher());
            var bar = new UpdateDownloadBar();
            int announced = 0;
            bar.Announced += (_, _) => announced++;
            Assert.Equal(Visibility.Collapsed, bar.Visibility); // no model

            bar.DataContext = model;
            Pump();
            Assert.Equal(Visibility.Collapsed, bar.Visibility); // idle
            Assert.Equal(0, announced);

            model.Begin("1.2.0", 74L * 1024 * 1024, Ct);
            Pump();
            Assert.Equal(Visibility.Visible, bar.Visibility);
            Assert.Equal(1, announced);
            Dictionary<string, FrameworkElement> ids = Index(bar);
            var progress = (ProgressBar)ids["UpdateDownload_Progress"];
            var cancel = (Button)ids["UpdateDownload_Cancel"];
            Assert.Equal("Update download progress", AutomationProperties.GetName(progress));
            Assert.Equal("Cancel download", AutomationProperties.GetName(cancel));
            Assert.True(cancel.Focusable);
            Assert.True(cancel.IsTabStop);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)cancel.Parent).Visibility);
            Assert.Equal(Visibility.Collapsed, ids["UpdateDownload_Dismiss"].Visibility);
            Assert.Equal("Downloading Folio 1.2.0 (74 MB)", ((TextBlock)ids["UpdateDownload_Message"]).Text);

            model.Report(42);
            Pump();
            Assert.Equal(1, announced); // progress is not announced
            AutomationPeer progressPeer = UIElementAutomationPeer.CreatePeerForElement(progress);
            var range = (IRangeValueProvider)progressPeer.GetPattern(PatternInterface.RangeValue);
            Assert.Equal(42, range.Value);
            Assert.Equal(0, range.Minimum);
            Assert.Equal(100, range.Maximum);
            Assert.Equal("42%", ((TextBlock)ids["UpdateDownload_Percent"]).Text);

            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(bar);
            Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
            Assert.Equal("UpdateDownloadBar", peer.GetAutomationId());
            Assert.Equal("Downloading Folio 1.2.0 (74 MB)", peer.GetName());
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(bar));

            Assert.True(cancel.Command.CanExecute(null));
            cancel.Command.Execute(null);
            model.ShowCancelled();
            Pump();
            Assert.Equal(3, announced); // cancelling, cancelled
            Assert.Equal(Visibility.Visible, bar.Visibility);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)cancel.Parent).Visibility);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)progress.Parent).Visibility);
            Button dismiss = (Button)ids["UpdateDownload_Dismiss"];
            Assert.Equal(Visibility.Visible, dismiss.Visibility);
            Assert.Equal("Dismiss", AutomationProperties.GetName(dismiss));
            Assert.StartsWith("Update download cancelled", peer.GetName(), StringComparison.Ordinal);

            dismiss.Command.Execute(null);
            Pump();
            Assert.Equal(Visibility.Collapsed, bar.Visibility);
        });
    }

    [Fact]
    public void The_simulated_updater_needs_an_overridden_data_folder()
    {
        var variables = new Dictionary<string, string> { [TestUpdateService.OfferVariable] = "9.9.9" };
        Assert.Null(TestUpdateService.FromEnvironment(false, variables.GetValueOrDefault, "1.0.0", NullLogger.Instance));
        Assert.Null(TestUpdateService.FromEnvironment(true, _ => null, "1.0.0", NullLogger.Instance));
        TestUpdateService? service = TestUpdateService.FromEnvironment(true, variables.GetValueOrDefault, "1.0.0", NullLogger.Instance);
        Assert.NotNull(service);
        Assert.Equal(UpdateAvailability.Allowed, service.Availability);
    }

    [Fact]
    public async Task The_simulated_download_holds_until_cancelled_and_can_fail()
    {
        var hold = new Dictionary<string, string> { [TestUpdateService.OfferVariable] = "9.9.9", [TestUpdateService.HoldAtVariable] = "3" };
        TestUpdateService service = TestUpdateService.FromEnvironment(true, hold.GetValueOrDefault, "1.0.0", NullLogger.Instance)!;
        UpdateOffer offer = (await service.CheckAsync(Ct))!;
        Assert.Equal("9.9.9", offer.Version);
        var seen = new List<int>();
        var reachedHold = new TaskCompletionSource();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task download = service.DownloadAsync(offer, p => { lock (seen) { seen.Add(p); } if (p == 3) reachedHold.TrySetResult(); }, cts.Token);
        await reachedHold.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(download.IsCompleted);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        Assert.Equal([0, 1, 2, 3], seen);

        var fail = new Dictionary<string, string>
        {
            [TestUpdateService.OfferVariable] = "9.9.9", [TestUpdateService.HoldAtVariable] = "1", [TestUpdateService.FailVariable] = "1",
        };
        TestUpdateService failing = TestUpdateService.FromEnvironment(true, fail.GetValueOrDefault, "1.0.0", NullLogger.Instance)!;
        await Assert.ThrowsAsync<System.IO.IOException>(() => failing.DownloadAsync(offer, null, Ct));
    }
}
