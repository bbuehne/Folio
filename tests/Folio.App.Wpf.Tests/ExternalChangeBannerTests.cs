using System.IO;
using System.Text;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The "changed on disk" banner and the tab marker (folio-e33.5, ADR 0360): the brushes resolve in the Fluent light, dark and
/// high contrast themes, the buttons shown are exactly the ones the notice offers, the bar is a named automation pane, and
/// it follows the view model. The notices come through the real path (a fake change source, the service, the state
/// machine); the dispatcher is the test thread's WPF dispatcher. Nothing is shown on screen (an off-screen, non-activating
/// window), and no real input is sent.
/// </summary>
public sealed class ExternalChangeBannerTests
{
    private static readonly string[] Themes = ["Light", "Dark", "HC"];

    private static ResourceDictionary Fluent(string theme) =>
        new() { Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute) };

    private static ResourceDictionary LoadShellResources()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Folio.App.Wpf", "Themes", "Shell.xaml")))
        {
            dir = dir.Parent;
        }

        string xaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Folio.App.Wpf", "Themes", "Shell.xaml"))
            .Replace("clr-namespace:Folio.App.Wpf\"", "clr-namespace:Folio.App.Wpf;assembly=Folio\"", StringComparison.Ordinal);
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_banner_and_marker_brushes_exist_in_every_Fluent_theme(string theme)
    {
        Sta.Run(() =>
        {
            ResourceDictionary fluent = Fluent(theme);
            string[] keys = [.. ExternalChangeBanner.ThemeResourceKeys, "AccentTextFillColorPrimaryBrush", "TextFillColorPrimaryBrush"];
            string[] missing = [.. keys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public void Show_changes_is_worded_for_the_buffer_and_buttons_follow_the_notice_actions()
    {
        var label = new ShowChangesLabelConverter();
        Assert.Equal("_Show diff", label.Convert(ExternalChangeKind.Diverged, typeof(string), null!, null!));
        Assert.Equal("_Show changes", label.Convert(ExternalChangeKind.ChangedOnDisk, typeof(string), null!, null!));
        Assert.Equal("Show diff", label.Convert(ExternalChangeKind.Diverged, typeof(string), "Name", null!));

        var offers = new OffersActionConverter();
        var deleted = new ExternalChangeNotice(
            ExternalChangeKind.Deleted, ExternalChangeActions.KeepOpenAsUnsaved | ExternalChangeActions.Close, null, null, null, DateTimeOffset.UnixEpoch);
        Assert.Equal(Visibility.Visible, offers.Convert(deleted, typeof(Visibility), "KeepOpenAsUnsaved", null!));
        Assert.Equal(Visibility.Visible, offers.Convert(deleted, typeof(Visibility), "Close", null!));
        Assert.Equal(Visibility.Collapsed, offers.Convert(deleted, typeof(Visibility), "Reload", null!));
        Assert.Equal(Visibility.Collapsed, offers.Convert(deleted, typeof(Visibility), "Dismiss", null!));
        Assert.Equal(Visibility.Collapsed, offers.Convert(null, typeof(Visibility), "Reload", null!));
    }

    [Fact]
    public void A_diverged_notice_shows_show_diff_reload_and_keep_mine_and_keep_mine_hides_the_bar()
    {
        Sta.Run(() =>
        {
            using var scene = new BannerScene("one\ntwo\n");
            scene.Build(dirty: true);
            scene.ExternalWrite("one\ntwo\nthree\n", FileChangeKind.Changed);
            scene.WaitFor(() => scene.Tab.ExternalChange.HasNotice);

            ExternalChangeBanner banner = scene.ShowBanner("Light");

            Assert.Equal(ExternalChangeKind.Diverged, scene.Tab.ExternalChange.Kind);
            Assert.Equal(Visibility.Visible, banner.Visibility);
            Assert.Equal(["Reload", "Show diff", "Keep mine"], scene.VisibleButtonNames(banner));
            Assert.Contains("changed on disk, and you have changes that are not saved", scene.TextOf(banner, "ExternalChangeMessage"));

            var peer = (FrameworkElementAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(banner);
            Assert.Equal("ExternalChangeBanner", peer.GetAutomationId());
            Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
            Assert.Equal(scene.Tab.ExternalChange.Message, peer.GetName());
            Assert.True(peer.IsControlElement());
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(banner));

            scene.Invoke(banner, "ExternalChange_KeepMine");
            scene.WaitFor(() => !scene.Tab.ExternalChange.HasNotice);
            scene.Layout();
            Assert.Equal(Visibility.Collapsed, banner.Visibility);
            Assert.True(scene.Tab.ExternalChange.IsDiverged);
        });
    }

    [Fact]
    public void On_hold_the_bar_is_shown_from_the_start_with_Resume_first_and_Resume_loads_and_hides_it()
    {
        Sta.Run(() =>
        {
            using var scene = new BannerScene("one\n");
            scene.Build(dirty: false);
            scene.Tab.SetHold(true);
            ExternalChangeBanner banner = scene.ShowBanner("Light");

            Assert.Equal(Visibility.Visible, banner.Visibility);
            Assert.Equal(["Resume updates"], scene.VisibleButtonNames(banner));
            Assert.Equal("Updates are on hold. No newer version of \"notes.md\" is waiting.", scene.TextOf(banner, "ExternalChangeMessage"));

            scene.ExternalWrite("one\ntwo\n", FileChangeKind.Changed);
            scene.WaitFor(() => scene.Tab.ExternalChange.HasNotice);
            scene.Layout();
            Assert.Equal(["Resume updates", "Reload", "Show changes", "Keep mine"], scene.VisibleButtonNames(banner));
            Assert.Equal("Updates are on hold. \"notes.md\" changed on disk at least once.", scene.TextOf(banner, "ExternalChangeMessage"));
            Assert.Equal("one\n", scene.Tab.Document.Text);

            scene.Invoke(banner, "ExternalChange_Resume");
            scene.WaitFor(() => scene.Tab.Document.Text == "one\ntwo\n");
            scene.Layout();
            Assert.False(scene.Tab.IsOnHold);
            Assert.Equal(Visibility.Collapsed, banner.Visibility);
        });
    }

    [Fact]
    public void An_unreadable_notice_offers_only_dismiss_and_dismiss_hides_the_bar()
    {
        Sta.Run(() =>
        {
            using var scene = new BannerScene("one\n");
            scene.Build(dirty: false);
            scene.Deliver(new FileChange(DateTimeOffset.UtcNow, scene.Path, FileChangeKind.Unreadable, null, null, Error: "Access is denied."));
            scene.WaitFor(() => scene.Tab.ExternalChange.HasNotice);

            ExternalChangeBanner banner = scene.ShowBanner("Light");

            Assert.Equal(ExternalChangeKind.Unreadable, scene.Tab.ExternalChange.Kind);
            Assert.Equal(["Dismiss"], scene.VisibleButtonNames(banner));

            scene.Invoke(banner, "ExternalChange_Dismiss");
            scene.WaitFor(() => !scene.Tab.ExternalChange.HasNotice);
            scene.Layout();
            Assert.Equal(Visibility.Collapsed, banner.Visibility);
        });
    }

    [Fact]
    public void The_banner_is_drawn_in_light_dark_and_high_contrast_and_can_be_saved_for_a_look()
    {
        Sta.Run(() =>
        {
            using var scene = new BannerScene("one\ntwo\n");
            scene.Build(dirty: true);
            scene.ExternalWrite("one\ntwo\nthree\n", FileChangeKind.Changed);
            scene.WaitFor(() => scene.Tab.ExternalChange.HasNotice);

            string? outDir = Environment.GetEnvironmentVariable("FOLIO_BANNER_SHOTS");
            foreach (string theme in Themes)
            {
                ExternalChangeBanner banner = scene.ShowBanner(theme);
                Assert.True(banner.ActualHeight > 40, $"The banner has no height in {theme}.");
                if (outDir is not null)
                {
                    Directory.CreateDirectory(outDir);
                    scene.Save(Path.Combine(outDir, $"external-change-diverged-{theme.ToLowerInvariant()}.png"));
                }
            }
        });
    }

    /// <summary>One file-backed tab on an app view model whose dispatcher is the test thread's, fed by a fake change source.</summary>
    private sealed class BannerScene : IDisposable
    {
        private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));
        private readonly Channel<ChangeEvent> _events = Channel.CreateUnbounded<ChangeEvent>();
        private readonly FileChangeMonitor _registrations = new();
        private AppViewModel? _app;
        private RecentStore? _recent;
        private Window? _host;

        public BannerScene(string text)
        {
            Directory.CreateDirectory(_dir);
            Path = System.IO.Path.Combine(_dir, "notes.md");
            File.WriteAllText(Path, text, new UTF8Encoding(false));
        }

        public string Path { get; }

        public DocumentTabViewModel Tab { get; private set; } = null!;

        /// <summary>Opens the file in a tab (off the UI thread, like a command would) with the app wired to this scene's change source.</summary>
        public void Build(bool dirty)
        {
            AppPaths paths = AppPaths.Resolve(_dir, _ => null, _ => _dir);
            _recent = new RecentStore(paths);
            _app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(Dispatcher.CurrentDispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), _recent);
            _app.AttachChangeMonitor(new Source(this), NullLogger.Instance);
            WindowViewModel window = _app.NewWindow();
            Tab = Task.Run(async () => (await window.OpenDocumentAsync(Path, CancellationToken.None)).Tab!).GetAwaiter().GetResult();
            if (dirty)
            {
                Tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "mine ")]);
            }
        }

        /// <summary>Another program writes <paramref name="text"/> and the monitor reports it.</summary>
        public void ExternalWrite(string text, FileChangeKind kind)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            File.WriteAllBytes(Path, bytes);
            Deliver(new FileChange(
                DateTimeOffset.UtcNow, PathPolicy.Normalize(Path), kind, Tab.Document.Disk?.Sha256,
                new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(Path), bytes)));
        }

        public void Deliver(FileChange change) => _events.Writer.TryWrite(change with { Path = PathPolicy.Normalize(Path) });

        /// <summary>Pumps the dispatcher until <paramref name="condition"/> holds (polling, bounded).</summary>
        public void WaitFor(Func<bool> condition)
        {
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException("The condition was not met within 20 s.");
                }

                Pump();
                Thread.Sleep(10);
            }
        }

        public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        /// <summary>A banner bound to the tab, in an off-screen non-activating window under the given Fluent theme, laid out.</summary>
        public ExternalChangeBanner ShowBanner(string theme)
        {
            _host?.Close();
            var banner = new ExternalChangeBanner { DataContext = Tab.ExternalChange };
            var host = new Window { Content = banner, Width = 640, SizeToContent = SizeToContent.Height };
            host.Resources.MergedDictionaries.Add(Fluent(theme));
            host.Resources.MergedDictionaries.Add(LoadShellResources());
            host.Background = (Brush)host.FindResource("ApplicationBackgroundBrush");
            host.Foreground = (Brush)host.FindResource("TextFillColorPrimaryBrush");
            _host = TestWindows.MakeNonActivating(host);
            _host.Show();
            Layout();
            return banner;
        }

        public void Layout()
        {
            Pump();
            _host?.UpdateLayout();
        }

        /// <summary>The accessible names of the banner's buttons that are shown, in order.</summary>
        public string[] VisibleButtonNames(ExternalChangeBanner banner) =>
        [
            .. Descendants<Button>(banner).Where(b => b.Visibility == Visibility.Visible).Select(AutomationProperties.GetName),
        ];

        public string TextOf(ExternalChangeBanner banner, string automationId) =>
            Descendants<TextBlock>(banner).First(t => AutomationProperties.GetAutomationId(t) == automationId).Text;

        public void Invoke(ExternalChangeBanner banner, string automationId)
        {
            Button button = Descendants<Button>(banner).First(b => AutomationProperties.GetAutomationId(b) == automationId);
            Assert.Equal(Visibility.Visible, button.Visibility);
            var peer = (ButtonAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(button);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
        }

        public void Save(string file)
        {
            var element = (FrameworkElement)_host!.Content;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(_host.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (DrawingContext context = backdrop.RenderOpen())
            {
                context.DrawRectangle(_host.Background, null, new Rect(0, 0, bitmap.Width, bitmap.Height));
            }

            bitmap.Render(backdrop);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using FileStream stream = File.Create(file);
            encoder.Save(stream);
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T match)
                {
                    yield return match;
                }

                foreach (T nested in Descendants<T>(child))
                {
                    yield return nested;
                }
            }
        }

        public void Dispose()
        {
            _host?.Close();
            _app?.Dispose();
            _recent?.Dispose();
            _registrations.Dispose();
            try
            {
                Directory.Delete(_dir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort.
            }
        }

        private sealed class Source(BannerScene scene) : IFileChangeSource
        {
            public ChannelReader<ChangeEvent> Events => scene._events.Reader;

            public IDisposable WatchFile(string path, string? knownSha256 = null) => new Watch();

            public SelfSaveRegistration Register(string path, string sha256) => scene._registrations.Register(path, sha256);

            private sealed class Watch : IDisposable
            {
                public void Dispose()
                {
                }
            }
        }
    }
}
