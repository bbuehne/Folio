using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Latex;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Watching;
using Folio.ViewModels;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Links;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The real WPF lists of Problems and of the LaTeX errors while an agent writes (folio-927.5, ADR 0861): the selected row, its
/// container and the scroll position survive an update, and the keyboard follows when the focused row goes away. The windows are
/// off screen and never activated, so the focus itself is a stand-in: no test here takes it from the person at the machine.
/// </summary>
public sealed class ListsKeepTheirPlaceTests(WpfUiThread ui) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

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

    private static Window Show(FrameworkElement content, double height)
    {
        Window host = TestWindows.MakeNonActivating(new Window { Width = 360, Height = height, Content = content });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        host.Show();
        host.UpdateLayout();
        return host;
    }

    private static T? Descendant<T>(DependencyObject root, Func<T, bool>? wanted = null)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match && (wanted is null || wanted(match)))
            {
                return match;
            }

            if (Descendant(child, wanted) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static ListBoxItem Container(ListBox list, object item) =>
        Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(item));

    private async Task IdleAsync() => await ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

    private static async Task Until(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>One paragraph with a broken link per number, after <paramref name="linesAbove"/> new lines.</summary>
    private static string Document(int linesAbove, IEnumerable<int> links) =>
        string.Concat(Enumerable.Repeat("text\n", linesAbove)) + string.Concat(links.Select(i => $"[link {i}](gone{i:D3}.md)\n"));

    [Fact]
    public Task The_Problems_list_keeps_selection_container_and_scroll_position_while_a_file_is_rewritten() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "a.md");
        File.WriteAllText(file, Document(0, Enumerable.Range(0, 100)));
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        WindowViewModel window = app.NewWindow();
        await window.OpenFolderAsync(root);
        ProblemsPanelViewModel model = window.Problems;
        model.RefreshDelay = TimeSpan.FromMilliseconds(20);
        model.Activate();
        await Until(() => model.Problems.Count == 100, "the first check");

        async Task RewriteAsync(string text, Func<bool> shown)
        {
            File.WriteAllText(file, text);
            model.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(root), file, FolderEntryChangeKind.Changed, false));
            await Until(shown, "the update");
            await IdleAsync();
        }

        var panel = new ProblemsPanel { DataContext = model };
        Window host = Show(panel, 600);
        try
        {
            ListBox list = Descendant<ListBox>(panel, l => AutomationProperties.GetAutomationId(l) == "ProblemsList")!;
            ProblemRowViewModel fifty = model.Problems[50];
            list.ScrollIntoView(fifty);
            await IdleAsync();
            ListBoxItem container = Container(list, fifty);
            container.IsSelected = true;
            Assert.Same(fifty, model.SelectedProblem);
            ScrollViewer scroll = Descendant<ScrollViewer>(list)!;
            double offset = scroll.VerticalOffset;
            Assert.True(offset > 0);

            // Every line moves.
            await RewriteAsync(Document(7, Enumerable.Range(0, 100)), () => fifty.Problem.Line == 58);
            Assert.Same(fifty, list.SelectedItem);
            Assert.Same(container, Container(list, fifty));
            Assert.True(container.IsSelected);
            Assert.Equal("a.md, line 58: Broken link: File not found: gone050.md", AutomationProperties.GetName(container));
            Assert.Equal(offset, scroll.VerticalOffset, 1.0);

            // A problem further down goes away and another comes: the selected row and its container are untouched.
            await RewriteAsync(Document(7, Enumerable.Range(0, 101).Where(i => i != 60)), () => model.Problems[^1].Message.Contains("gone100", StringComparison.Ordinal));
            Assert.Same(container, Container(list, fifty));
            Assert.Same(fifty, list.SelectedItem);
            Assert.Equal(offset, scroll.VerticalOffset, 1.0);

            // The selected problem is fixed: the next one is selected in the list too.
            ProblemRowViewModel next = model.Problems[51];
            await RewriteAsync(Document(7, Enumerable.Range(0, 101).Where(i => i is not (50 or 60))), () => model.Problems.Count == 99);
            Assert.Same(next, model.SelectedProblem);
            Assert.Same(next, list.SelectedItem);
            Assert.True(Container(list, next).IsSelected);
        }
        finally
        {
            host.Close();
        }
    });

    /// <summary>What the LaTeX error panel binds to, without a compile (the real session is tested in the view model tests).</summary>
    private sealed class Problems : INotifyPropertyChanged
    {
        private LatexDiagnosticItem? _selected;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<LatexDiagnosticItem> Diagnostics { get; } = [];

        public string DiagnosticsSummary => "Problems";

        public bool HasDiagnostics => true;

        public LatexDiagnosticItem? SelectedDiagnostic
        {
            get => _selected;
            set
            {
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedDiagnostic)));
            }
        }

        public void Set(params (int Line, string Message)[] errors) =>
            SelectedDiagnostic = ListSync.Update(
                Diagnostics,
                [.. errors.Select(e => new LatexDiagnostic(LatexDiagnosticSeverity.Error, LatexDiagnosticKind.Error, "main.tex", @"C:\main.tex", e.Line, e.Message))],
                LatexDiagnosticItem.Keys,
                (row, d) => row.Line == d.Line,
                d => new LatexDiagnosticItem(d),
                (row, d) => row.Update(d),
                selected: SelectedDiagnostic);
    }

    [Fact]
    public Task The_LaTeX_problems_keep_selection_and_container_from_compile_to_compile() => ui.RunAsync(async () =>
    {
        var model = new Problems();
        model.Set((3, "one"), (5, "two"), (9, "three"));
        var panel = new LatexErrorPanel { DataContext = model };
        Window host = Show(panel, 300);
        try
        {
            ListBox list = panel.Items;
            LatexDiagnosticItem two = model.Diagnostics[1];
            ListBoxItem container = Container(list, two);
            container.IsSelected = true;
            Assert.Same(two, model.SelectedDiagnostic);

            model.Set((1, "new"), (4, "one"), (6, "two"), (10, "three"));
            await IdleAsync();
            Assert.Same(two, list.SelectedItem);
            Assert.Same(container, Container(list, two));
            Assert.Equal("Error: main.tex:6: two", AutomationProperties.GetName(container));

            model.Set((1, "new"), (4, "one"));
            await IdleAsync();
            Assert.Same(model.Diagnostics[1], list.SelectedItem);
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public Task The_keyboard_goes_to_the_row_that_took_the_place_of_the_focused_one_and_is_never_taken_from_elsewhere() => ui.RunAsync(async () =>
    {
        var model = new Problems();
        model.Set((3, "one"), (5, "two"), (9, "three"));
        var list = new ListBox { ItemsSource = model.Diagnostics, DataContext = model };
        list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding(nameof(Problems.SelectedDiagnostic)) { Mode = System.Windows.Data.BindingMode.TwoWay });
        IInputElement? focused = null;
        var given = new List<UIElement>();
        _ = new ListFocusKeeper(list) { FocusedElement = () => focused, Focus = given.Add };
        Window host = Show(list, 300);
        try
        {
            void FocusRow(LatexDiagnosticItem item)
            {
                ListBoxItem row = Container(list, item);
                row.IsSelected = true;
                focused = row;
                row.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, list, row) { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            }

            // Another row goes: the focused one keeps its container, and nothing is done.
            FocusRow(model.Diagnostics[1]);
            model.Set((5, "two"), (9, "three"));
            await IdleAsync();
            Assert.Empty(given);

            // The focused row goes: the keyboard follows the selection.
            model.Set((9, "three"));
            await IdleAsync();
            Assert.Same(Container(list, model.Diagnostics[0]), Assert.Single(given));

            // The user went elsewhere: the keyboard stays there.
            given.Clear();
            model.Set((9, "three"), (12, "four"));
            await IdleAsync();
            FocusRow(model.Diagnostics[0]);
            focused = host;
            model.Set((12, "four"));
            await IdleAsync();
            Assert.Empty(given);

            // The last row goes: the empty list keeps the keyboard.
            FocusRow(model.Diagnostics[0]);
            model.Set();
            await IdleAsync();
            Assert.Same(list, Assert.Single(given));
        }
        finally
        {
            host.Close();
        }
    });
}
