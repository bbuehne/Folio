using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The addresses and snippets in the Inbox panel's items (folio-zsd, ADR 0844 decision 2, amended), in a real panel on the test UI
/// thread with a fake browser and clipboard (no WebView2, no input, nothing activated): each address is a button named with the
/// whole address that shows it whole and opens it through the launcher only when invoked; each snippet is read-only monospace text
/// of a bounded height with its whole text copied; Copy confirms; an update keeps the rows that did not change (and the keyboard
/// in them); and the brushes exist in every Fluent theme.
/// </summary>
public sealed class InboxPanelPartsTests(WpfUiThread ui)
{
    private static string? Attr(XElement e, string localName) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value;

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_panel_brushes_exist_in_every_Fluent_theme(string theme)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without an Application
        Sta.Run(() =>
        {
            var fluent = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
            };
            string[] missing = [.. InboxPanel.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public void The_rows_are_below_the_texts_and_every_control_has_a_name_with_the_address_or_snippet()
    {
        XDocument doc = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml"));
        XElement ById(string id) => doc.Descendants().First(e => Attr(e, "AutomationProperties.AutomationId") == id);

        // The texts stay plain, read-only boxes.
        foreach (string id in new[] { "InboxItemTitle", "InboxItemBody", "InboxItemRecommend", "InboxItemBecause" })
        {
            Assert.Equal("{StaticResource SessionText}", Attr(ById(id), "Style"));
        }

        XElement parts = ById("InboxItemParts");
        Assert.Equal("{Binding Parts}", Attr(parts, "ItemsSource"));
        Assert.Equal("False", Attr(parts, "Focusable"));
        Assert.Equal("InboxItemBecause", Attr(parts.ElementsBeforeSelf().Last(), "AutomationProperties.AutomationId"));

        XElement address = ById("InboxAddress");
        Assert.Equal("Button", address.Name.LocalName);
        Assert.Equal("{Binding OpenCommand}", Attr(address, "Command"));
        Assert.Equal("{Binding OpenName}", Attr(address, "AutomationProperties.Name"));
        Assert.Equal("{Binding Text}", Attr(address.Elements().Single(), "Text")); // the whole address, as it is opened
        Assert.Null(address.Elements().Single().Attribute("TextTrimming"));
        Assert.Equal("Wrap", Attr(address.Elements().Single(), "TextWrapping"));

        foreach (XElement copy in doc.Descendants().Where(e => Attr(e, "AutomationProperties.AutomationId") == "InboxPartCopy"))
        {
            Assert.Equal("{Binding CopyCommand}", Attr(copy, "Command"));
            Assert.Equal("{Binding CopyName}", Attr(copy, "AutomationProperties.Name"));
        }

        XElement snippet = ById("InboxSnippet");
        Assert.Equal("{Binding Text, Mode=OneWay}", Attr(snippet, "Text"));
        Assert.Equal("{StaticResource SessionText}", Attr(snippet, "Style")); // read-only
        Assert.Contains("Cascadia Mono", Attr(snippet, "FontFamily"), StringComparison.Ordinal);
        Assert.Equal("120", Attr(snippet, "MaxHeight"));
        Assert.Equal("Auto", Attr(snippet, "VerticalScrollBarVisibility"));

        // Confirmations and failures are announced.
        foreach (XElement status in doc.Descendants().Where(e => Attr(e, "AutomationProperties.AutomationId") == "InboxPartStatus"))
        {
            Assert.Equal("Polite", Attr(status, "LiveAnnounce.Setting"));
            Assert.Equal("{Binding StatusText}", Attr(status, "Text"));
        }

        // Nothing in the panel's code opens or copies by itself: no launcher, clipboard or process in its code-behind.
        string code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml.cs"));
        foreach (string word in new[] { "Process", "Launcher", "Clipboard", "OpenCommand", "CopyCommand", "TryOpen" })
        {
            Assert.DoesNotContain(word, code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_count_badge_is_as_wide_as_its_text_and_does_not_fill_the_header()
    {
        XDocument doc = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml"));
        XElement badge = doc.Descendants().First(e => Attr(e, "AutomationProperties.AutomationId") == "InboxBadge").Parent!;

        // The last child of a DockPanel fills what is left unless it is aligned.
        Assert.Equal("Border", badge.Name.LocalName);
        Assert.Equal("Left", Attr(badge, "HorizontalAlignment"));
    }

    [Fact]
    public Task Addresses_and_snippets_are_named_shown_whole_and_opened_or_copied_only_when_invoked() => ui.RunAsync(async () =>
    {
        var launcher = new RecordingLauncher();
        var clipboard = new RecordingClipboard();
        var inbox = new InboxViewModel(new InlineDispatcher());
        inbox.AttachShell(launcher, clipboard);
        string longAddress = "https://example.com/" + string.Concat(Enumerable.Repeat("segment-", 150)) + "end?q=1";
        string script = string.Join('\n', Enumerable.Range(0, 300).Select(i => "line " + i));
        IInboxSessionSink sink = Connect(inbox);
        sink.Receive(new SessionItemAdd(
            "s-1", "q1", InboxItemKind.Question, "Open https://example.com/start", $"Details at {longAddress} and run `dotnet test --filter A&B` or\n```\n{script}\n```",
            ["Yes"], null, null, InboxPriority.Medium, false));

        var panel = new InboxPanel { DataContext = new { Inbox = inbox } };
        var host = TestWindows.MakeNonActivating(new Window { Width = 360, Height = 900, Content = panel });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        host.Show();
        try
        {
            host.UpdateLayout();
            List<FrameworkElement> addresses = Find(panel, "InboxAddress");
            Assert.Equal(["https://example.com/start", longAddress], addresses.Select(a => ((TextBlock)((Button)a).Content).Text));
            Assert.Equal(["Open https://example.com/start", "Open " + longAddress], addresses.Select(AutomationProperties.GetName));

            // A long address wraps within the panel: whole, never cut off at the edge.
            var longText = (TextBlock)((Button)addresses[1]).Content;
            Assert.True(longText.ActualWidth <= 360, $"width {longText.ActualWidth}");
            Assert.True(longText.ActualHeight > longText.FontSize * 3, $"height {longText.ActualHeight}");
            Assert.Equal(TextTrimming.None, longText.TextTrimming);

            // The snippets: monospace, read-only, bounded, whole text.
            List<FrameworkElement> snippets = Find(panel, "InboxSnippet");
            Assert.Equal(["dotnet test --filter A&B", script], snippets.Select(s => ((TextBox)s).Text));
            Assert.All(snippets, s =>
            {
                var box = (TextBox)s;
                Assert.True(box.IsReadOnly);
                Assert.Contains("Cascadia Mono", box.FontFamily.Source, StringComparison.Ordinal);
                Assert.True(box.ActualHeight <= 120.5, $"height {box.ActualHeight}");
            });
            Assert.True(((TextBox)snippets[1]).ExtentHeight > 120, "the long text scrolls");
            List<FrameworkElement> copies = Find(panel, "InboxPartCopy");
            Assert.Equal(
                ["Copy https://example.com/start", "Copy " + longAddress, "Copy text: dotnet test --filter A&B", "Copy text: " + string.Join(' ', Enumerable.Range(0, 20).Select(i => "line " + i))[..60] + "..."],
                copies.Select(AutomationProperties.GetName));

            // Nothing opened or copied by being shown.
            Assert.Empty(launcher.Opened);
            Assert.Empty(clipboard.Written);

            // A screen reader or key press invokes the link: the shown address goes to the launcher.
            Invoke(addresses[1]); // the peer clicks through the dispatcher
            await Settle(() => launcher.Opened.Count == 1);
            Assert.Equal([new Uri(longAddress)], launcher.Opened);
            Assert.Equal(longAddress, launcher.Opened[0].AbsoluteUri);

            // Copy puts the shown text, whole, on the clipboard and confirms.
            Invoke(copies[3]);
            await Settle(() => clipboard.Written.Count == 1);
            Assert.Equal(script, clipboard.Written[0]);
            host.UpdateLayout();
            Assert.Contains(Find(panel, "InboxPartStatus"), s => s is TextBlock { Text: "Copied", Visibility: Visibility.Visible });

            // The answer, the choices and the confirm step were not touched.
            InboxItemViewModel item = inbox.Sessions.Single().Items.Single();
            Assert.Equal(string.Empty, item.DraftText);
            Assert.Equal(InboxAnswerState.None, item.State);
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public Task An_update_keeps_the_rows_that_did_not_change_and_the_keyboard_in_them() => ui.RunAsync(async () =>
    {
        var inbox = new InboxViewModel(new InlineDispatcher());
        inbox.AttachShell(new RecordingLauncher(), new RecordingClipboard());
        IInboxSessionSink sink = Connect(inbox);
        sink.Receive(new SessionItemAdd("s-1", "q1", InboxItemKind.Task, "Check", "See https://a.example/ and `keep`", [], null, null, InboxPriority.Medium, false));
        var panel = new InboxPanel { DataContext = new { Inbox = inbox } };
        var host = TestWindows.MakeNonActivating(new Window { Width = 360, Height = 700, Content = panel });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        host.Show();
        try
        {
            host.UpdateLayout();
            FrameworkElement link = Find(panel, "InboxAddress").Single();
            // The window is never activated, so the focus asked for here is the window's logical focus.
            FocusManager.SetFocusedElement(host, link);
            Assert.Same(link, FocusManager.GetFocusedElement(host));

            sink.Receive(new SessionItemUpdate("s-1", "q1", Body: "New first https://z.example/ then See https://a.example/ and `keep`"));
            host.UpdateLayout();
            await Task.Yield();

            List<FrameworkElement> links = Find(panel, "InboxAddress");
            Assert.Equal(["https://z.example/", "https://a.example/"], links.Select(a => ((TextBlock)((Button)a).Content).Text));
            Assert.Contains(link, links); // the same element, kept for the address that stayed
            Assert.True(link.IsLoaded);
            Assert.Same(link, FocusManager.GetFocusedElement(host));
        }
        finally
        {
            host.Close();
        }
    });

    private static IInboxSessionSink Connect(InboxViewModel inbox)
    {
        var hello = new SessionHello("s-1", "Work", @"C:\src", "test/1");
        return ((IInboxHost)inbox).AttachAsync(hello, new NullPeer(), CancellationToken.None).GetAwaiter().GetResult().Sink!;
    }

    private static List<FrameworkElement> Find(DependencyObject root, string automationId)
    {
        var found = new List<FrameworkElement>();
        void Walk(DependencyObject node)
        {
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(node, i);
                if (child is FrameworkElement e && AutomationProperties.GetAutomationId(e) == automationId)
                {
                    found.Add(e);
                }

                Walk(child);
            }
        }

        Walk(root);
        return found;
    }

    private static void Invoke(FrameworkElement button) =>
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();

    private static async Task Settle(Func<bool> done)
    {
        for (int i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Folio.slnx not found above the test folder.");
    }

    private sealed class RecordingLauncher : IExternalLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return true;
        }
    }

    private sealed class RecordingClipboard : IClipboard
    {
        public List<string> Written { get; } = [];

        public Task SetTextAsync(string text)
        {
            Written.Add(text);
            return Task.CompletedTask;
        }

        public Task SetRichTextAsync(ClipboardRichText content) => Task.CompletedTask;

        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);

        public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
    }

    private sealed class NullPeer : IInboxSessionPeer
    {
        public Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReportAsync(SessionError error, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
