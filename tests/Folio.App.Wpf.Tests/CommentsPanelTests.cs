using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Settings;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Comments;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Comments;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Comments panel over a real store (ADR 0869, third addendum; folio-d64.6.3): names for screen readers, plain text, and the
/// keyboard's place when somebody else changes the comments. The windows are off screen and never activated, so the keyboard is a
/// stand-in: no test here takes it from the person at the machine.
/// </summary>
public sealed class CommentsPanelTests(WpfUiThread ui) : IDisposable
{
    private const string Text = "# Title\n\nThe quick brown fox.\n\nA second paragraph.\n\nA third one.\n";
    private static readonly CommentAuthor Agent = new(CommentAuthorKind.Agent, "Claude");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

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
            string[] missing = [.. CommentsPanel.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public Task Every_comment_reply_and_button_has_a_name_and_written_text_is_plain() => RunAsync(async s =>
    {
        ReviewComment one = await s.AddAsync("brown fox", "Which fox?");
        await s.Store.ReplyAsync(s.File, one.Id, "See [this](https://example.com)", Agent, cancellationToken: Ct);
        ReviewComment done = await s.AddAsync("third one", "Done already");
        await s.Store.ResolveAsync(s.File, done.Id, Agent, Ct);
        await s.ChangedAsync();

        Assert.Equal(AutomationControlType.Pane, UIElementAutomationPeer.CreatePeerForElement(s.Panel).GetAutomationControlType());
        Region row = Assert.Single(s.Rows());
        Assert.StartsWith("Comment, Line 3, ", AutomationProperties.GetName(row), StringComparison.Ordinal);
        Assert.EndsWith(", 1 reply: Which fox?", AutomationProperties.GetName(row), StringComparison.Ordinal);
        Assert.True(row.Focusable && KeyboardNavigation.GetIsTabStop(row));
        Assert.Equal("Go to comment: Which fox?", AutomationProperties.GetName(s.Button(row, "CommentGoTo")));
        Assert.Equal("Resolve comment: Which fox?", AutomationProperties.GetName(s.Button(row, "CommentResolve")));
        Assert.All(All<Button>(s.Panel).Where(b => b.IsVisible), b => Assert.False(string.IsNullOrEmpty(UIElementAutomationPeer.CreatePeerForElement(b).GetName())));

        TextBox reply = All<TextBox>(row).Single(t => t.Text.Contains("example.com", StringComparison.Ordinal));
        Assert.Equal("See [this](https://example.com)", reply.Text);
        Assert.True(reply.IsReadOnly);
        Assert.Empty(All<TextBlock>(row).SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>()));

        s.Model.IsResolvedExpanded = true;
        s.Panel.UpdateLayout();
        Region resolved = s.Rows()[1];
        Assert.StartsWith("Resolved comment, ", AutomationProperties.GetName(resolved), StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, s.Button(resolved, "CommentReopen").Visibility);
        Assert.Equal(Visibility.Collapsed, s.Button(resolved, "CommentResolve").Visibility);
    });

    [Fact]
    public Task A_refresh_keeps_the_box_the_keyboard_is_in_with_its_text_and_caret() => RunAsync(async s =>
    {
        ReviewComment one = await s.AddAsync("brown fox", "one");
        ReviewComment two = await s.AddAsync("second paragraph", "two");
        await s.ChangedAsync();
        CommentItemViewModel row = s.Model.Open[1];
        row.ReplyCommand.Execute(null);
        await s.IdleAsync();
        TextBox box = Assert.IsType<TextBox>(s.Given[^1]);
        Assert.Equal("ReplyBox", box.Name);
        box.Text = "half a reply";
        box.Select(4, 3);
        s.Focused = box;
        s.Given.Clear();

        // An agent resolves the comment that is being answered: the row moves to the other list, and its container is made again.
        await s.Store.ResolveAsync(s.File, two.Id, Agent, Ct);
        await s.ChangedAsync();
        Assert.True(s.Model.IsResolvedExpanded);
        TextBox after = Assert.IsType<TextBox>(Assert.Single(s.Given));
        Assert.Equal("ReplyBox", after.Name);
        Assert.Same(row, after.DataContext);
        Assert.Equal("half a reply", after.Text);
        Assert.Equal(4, after.SelectionStart);
        Assert.Equal(3, after.SelectionLength);

        // Another comment changes: nothing is done to the keyboard.
        s.Focused = after;
        s.Given.Clear();
        await s.Store.ReplyAsync(s.File, one.Id, "Hello", Agent, cancellationToken: Ct);
        await s.ChangedAsync();
        Assert.Empty(s.Given);
    });

    [Fact]
    public Task The_keyboard_follows_an_action_in_the_panel_and_is_never_taken_from_elsewhere() => RunAsync(async s =>
    {
        await s.AddAsync("brown fox", "one");
        await s.AddAsync("second paragraph", "two");
        await s.AddAsync("third one", "three");
        await s.ChangedAsync();
        CommentItemViewModel two = s.Model.Open[1];

        s.Focused = s.Button(s.Rows()[0], "CommentResolve");
        await s.Model.Open[0].ResolveCommand.ExecuteAsync(null);
        await s.IdleAsync();
        Assert.Same(two, Assert.IsType<Region>(s.Given[^1]).DataContext);

        // The person went back to the document while the store was written.
        s.Given.Clear();
        s.Focused = s.Outside;
        await two.ResolveCommand.ExecuteAsync(null);
        await s.IdleAsync();
        Assert.Empty(s.Given);

        // And what another process writes moves nothing either.
        await s.Store.ReplyAsync(s.File, s.Model.Open[0].Id, "Hello", Agent, cancellationToken: Ct);
        await s.ChangedAsync();
        Assert.Empty(s.Given);
    });

    [Fact]
    public Task Down_and_up_go_from_comment_to_comment_and_Escape_closes() => RunAsync(async s =>
    {
        await s.AddAsync("brown fox", "one");
        await s.AddAsync("second paragraph", "two");
        await s.ChangedAsync();
        Region[] rows = s.Rows();

        s.Press(rows[0], Key.Down);
        Assert.Same(rows[1], s.Given[^1]);
        s.Press(rows[1], Key.Up);
        Assert.Same(rows[0], s.Given[^1]);

        int closed = 0;
        s.Panel.CloseRequested += (_, _) => closed++;
        s.Press(rows[0], Key.Escape);
        Assert.Equal(1, closed);
    });

    [Fact]
    public Task The_panel_opens_at_its_first_comment_or_its_close_button() => RunAsync(async s =>
    {
        Assert.True(s.Panel.FocusPanel());
        Assert.Equal("CommentsClose", AutomationProperties.GetAutomationId((DependencyObject)s.Given[^1]));
        await s.AddAsync("brown fox", "one");
        await s.ChangedAsync();
        Assert.True(s.Panel.FocusPanel());
        Assert.Same(s.Rows()[0], s.Given[^1]);
        s.Panel.Visibility = Visibility.Collapsed;
        Assert.False(s.Panel.FocusPanel());
    });

    [Fact]
    public Task Without_a_document_the_panel_says_so() => RunAsync(async s =>
    {
        s.Panel.DataContext = null;
        await s.IdleAsync();
        Assert.Equal(["No document is open."], All<TextBlock>(s.Panel).Where(t => t.IsVisible && AutomationProperties.GetAutomationId(t).StartsWith("Comments", StringComparison.Ordinal)).Select(t => t.Text));
    });

    [Fact]
    public Task The_main_window_shows_the_panel_for_the_tab_in_front_and_its_notice_in_the_status_bar() => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent, out CommentStore store);
        using (recent)
        {
            string file = Path.Combine(_dir, "a.md");
            File.WriteAllText(file, Text);
            WindowViewModel model = app.NewWindow();
            DocumentTabViewModel tab = (await model.OpenDocumentAsync(file, Ct)).Tab!;
            PanelLayoutTests.EnsureApplicationResources();
            MainWindow window = TestWindows.MakeNonActivating(new MainWindow(app, model, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            window.Width = 1200;
            window.Height = 700;
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.False(window.CommentsPane.IsVisible);
                model.IsCommentsPanelOpen = true;
                model.IsActivityPanelOpen = true;
                window.UpdateLayout();
                Assert.True(window.CommentsPane.IsVisible);
                Assert.Same(tab.Comments, window.CommentsPane.DataContext);
                double commentsLeft = window.CommentsPane.TranslatePoint(new Point(0, 0), window).X;
                Assert.True(commentsLeft < window.ActivityPane.TranslatePoint(new Point(0, 0), window).X, "Comments is left of Activity");
                Assert.True(window.CommentsPane.ActualWidth >= 200);

                tab.SetCommentNotice("Agent (Claude) replied.");
                window.UpdateLayout();
                Assert.Equal("Agent (Claude) replied.", All<TextBlock>(window).Single(t => AutomationProperties.GetAutomationId(t) == "StatusComments" && t.IsVisible).Text);

                DocumentTabViewModel other = model.NewDocument();
                window.UpdateLayout();
                Assert.Same(other.Comments, window.CommentsPane.DataContext);
                await other.Comments.WhenIdleAsync();
                await tab.Comments.WhenIdleAsync();
            }
            finally
            {
                window.CloseFromViewModel();
            }
        }
    });

    [Fact]
    public void The_stored_comments_card_deletes_all_after_asking()
    {
        string dir = Path.Combine(_dir, "settings");
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        Sta.Run(() =>
        {
            using var store = new SettingsStore(paths);
            using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs(), services: new SettingsWindowServices
            {
                DeleteAllComments = () => Task.FromResult(new CommentDeleteAllResult(CommentStatus.Done, 2, 0, null)),
            });
            var window = new SettingsWindow(model);
            model.ShowPage("files");
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(900, 640));
            root.Arrange(new Rect(0, 0, 900, 640));
            root.UpdateLayout();

            ButtonBase button = Logical(window).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == "Settings_DeleteAllComments");
            Assert.True(button.IsEnabled);
            Assert.True(model.Rows["#commentsStorage"].IsVisible);
        });
    }

    // ---- a panel with a document, a store and a stand-in for the keyboard ----------------------------------------------

    private AppViewModel NewApp(out RecentStore recent, out CommentStore store)
    {
        Directory.CreateDirectory(_dir);
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        recent = new RecentStore(paths);
        store = CommentStore.For(paths);
        var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        app.AttachComments(store);
        return app;
    }

    private Task RunAsync(Func<Scene, Task> test) => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent, out CommentStore store);
        using (recent)
        {
            string file = Path.Combine(_dir, "a.md");
            File.WriteAllText(file, Text);
            DocumentTabViewModel tab = (await app.NewWindow().OpenDocumentAsync(file, Ct)).Tab!;
            await tab.Comments.WhenIdleAsync();
            var scene = new Scene(store, file, tab.Comments, ui.Dispatcher);
            try
            {
                await test(scene);
                await tab.Comments.WhenIdleAsync();
            }
            finally
            {
                scene.Close();
            }
        }
    });

    private sealed class Scene
    {
        private readonly Dispatcher _dispatcher;
        private readonly Window _host;

        public Scene(CommentStore store, string file, CommentsPanelViewModel model, Dispatcher dispatcher)
        {
            (Store, File, Model, _dispatcher) = (store, file, model, dispatcher);
            Panel = new CommentsPanel
            {
                DataContext = model,
                FocusedElement = () => Focused,
                GiveFocus = element =>
                {
                    Given.Add(element);
                    return true;
                },
            };
            PanelLayoutTests.EnsureApplicationResources();
            var content = new DockPanel();
            DockPanel.SetDock(Outside, Dock.Top);
            content.Children.Add(Outside);
            content.Children.Add(Panel);
            _host = TestWindows.MakeNonActivating(new Window { Width = 340, Height = 700, Content = content });
            _host.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            _host.Show();
            _host.UpdateLayout();
        }

        public CommentStore Store { get; }

        public string File { get; }

        public CommentsPanelViewModel Model { get; }

        public CommentsPanel Panel { get; }

        /// <summary>Another part of the window.</summary>
        public TextBox Outside { get; } = new();

        public IInputElement? Focused { get; set; }

        public List<UIElement> Given { get; } = [];

        public async Task<ReviewComment> AddAsync(string passage, string text)
        {
            int at = Text.IndexOf(passage, StringComparison.Ordinal);
            int line = Text[..at].Count(c => c == '\n') + 1;
            int column = at - (Text.LastIndexOf('\n', at) + 1) + 1;
            CommentAnchor anchor = CommentAnchors.Create(Text, new CommentRange(line, column, line, column + passage.Length))!;
            return (await Store.AddAsync(File, anchor, text, [], Ct)).Comment!;
        }

        /// <summary>The model reads the store again, as it does when the folder changed.</summary>
        public async Task ChangedAsync()
        {
            Model.OnShown();
            await Model.WhenIdleAsync();
            await IdleAsync();
        }

        public async Task IdleAsync()
        {
            await _dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            Panel.UpdateLayout();
        }

        public Region[] Rows() => [.. All<Region>(Panel).Where(r => r.Name == "CommentRow" && r.IsVisible)];

        public Button Button(DependencyObject row, string id) => All<Button>(row).Single(b => AutomationProperties.GetAutomationId(b) == id);

        public void Press(UIElement target, Key key) => target.RaiseEvent(
            new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        public void Close() => _host.Close();
    }

    private static IEnumerable<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (T below in All<T>(child))
            {
                yield return below;
            }
        }
    }

    private static IEnumerable<DependencyObject> Logical(DependencyObject root)
    {
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (DependencyObject below in Logical(child))
            {
                yield return below;
            }
        }
    }
}
