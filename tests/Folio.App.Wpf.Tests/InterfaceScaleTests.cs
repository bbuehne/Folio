using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Folio.App.Wpf.Display;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Settings;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The interface scale on Folio's own windows (folio-4x5.16, ADR 0734): one shared layout transform at each window's content,
/// fixed-size dialogs grow with it (within the work area), and the Windows text size reader. No window is shown.
/// </summary>
public sealed class InterfaceScaleTests
{
    [Fact]
    public void Attached_windows_draw_their_content_at_the_scale_and_follow_changes()
    {
        Sta.Run(() =>
        {
            try
            {
                var content = new Grid();
                var window = new Window { Width = 600, Height = 400, MinWidth = 300, Content = content };
                InterfaceScaling.Attach(window, scaleSize: true);
                Assert.Equal(1.0, InterfaceScaling.ScaleOf(window));
                Assert.Equal(600, window.Width);

                InterfaceScaling.SetScale(1.5);
                var scale = (ScaleTransform)content.LayoutTransform;
                Assert.Equal(1.5, scale.ScaleX);
                Assert.Equal(1.5, scale.ScaleY);
                Rect work = SystemParameters.WorkArea;
                Assert.Equal(Math.Min(900, Math.Max(600, work.Width * 0.95)), window.Width);
                Assert.Equal(Math.Min(600, Math.Max(400, work.Height * 0.95)), window.Height);
                Assert.Equal(450, window.MinWidth);

                // The main window keeps the size the user gave it.
                var mainContent = new DockPanel();
                var main = new Window { Width = 1100, Height = 720, Content = mainContent };
                InterfaceScaling.Attach(main, scaleSize: false);
                Assert.Equal(1.5, InterfaceScaling.ScaleOf(main)); // a window attached later starts at the current scale
                Assert.Equal(1100, main.Width);

                InterfaceScaling.SetScale(1.0);
                Assert.Equal(600, window.Width);
                Assert.Equal(400, window.Height);
                Assert.Equal(300, window.MinWidth);
                Assert.Throws<ArgumentOutOfRangeException>(() => InterfaceScaling.SetScale(0));
            }
            finally
            {
                InterfaceScaling.SetScale(1.0);
            }
        });
    }

    [Fact]
    public void Scaled_content_measures_larger_and_keeps_its_automation_ids()
    {
        Sta.Run(() =>
        {
            try
            {
                var button = new Button { Content = "Save", Padding = new Thickness(8) };
                System.Windows.Automation.AutomationProperties.SetAutomationId(button, "Probe");
                var root = new StackPanel { Children = { button } };
                var window = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = root };
                InterfaceScaling.Attach(window, scaleSize: true);

                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Size normal = root.DesiredSize;
                InterfaceScaling.SetScale(1.75);
                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Size scaled = root.DesiredSize;
                Assert.Equal(normal.Width * 1.75, scaled.Width, 3);
                Assert.Equal(normal.Height * 1.75, scaled.Height, 3);
                Assert.Equal("Probe", System.Windows.Automation.AutomationProperties.GetAutomationId(button));
            }
            finally
            {
                InterfaceScaling.SetScale(1.0);
            }
        });
    }

    [Fact]
    public void The_settings_window_is_scaled_and_grows_with_the_interface()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        try
        {
            Sta.Run(() =>
            {
                try
                {
                    InterfaceScaling.SetScale(1.25);
                    using var store = new SettingsStore(paths);
                    using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs());
                    var window = new SettingsWindow(model);
                    Assert.Equal(1.25, InterfaceScaling.ScaleOf(window));
                    Rect work = SystemParameters.WorkArea;
                    // 920 is the redesigned window's design width (SettingsWindow.xaml, folio-5l5; it was 620).
                    Assert.Equal(Math.Min(920 * 1.25, Math.Max(920, work.Width * 0.95)), window.Width);
                }
                finally
                {
                    InterfaceScaling.SetScale(1.0);
                }
            });
        }
        finally
        {
            if (Directory.Exists(dir)) { Directory.Delete(dir, recursive: true); }
        }
    }

    [Fact]
    public void The_windows_text_size_reads_as_a_factor_from_one_to_two_and_a_quarter()
    {
        // Reads only: the test never changes the Windows setting (it belongs to the user, outside this repo).
        double factor = 0;
        Sta.Run(() => factor = WindowsTextScale.Read(NullLogger.Instance));
        Assert.InRange(factor, ZoomLevels.MinWindowsTextScale, ZoomLevels.MaxWindowsTextScale);

        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
        if (key?.GetValue("TextScaleFactor") is int percent)
        {
            Assert.Equal(ZoomLevels.NormalizeWindowsTextScale(percent / 100.0), factor, 3); // WinRT and the stored value agree
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"Windows text size on this machine: {factor}");
    }
}
