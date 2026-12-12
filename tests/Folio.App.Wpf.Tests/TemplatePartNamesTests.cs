using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The names given to the nameless buttons of the theme's templates (folio-8gx.2, ADR 0815): the scroll bar's page and
/// line buttons and a tree item's expander. The FlaUI audit (AccessibilityAuditTests) checks the running app; these pin
/// the mapping without a window.
/// </summary>
public sealed class TemplatePartNamesTests
{
    [Fact]
    public void Scroll_bar_buttons_are_named_by_their_command() =>
        Sta.Run(() =>
        {
            Assert.Equal("Page up", TemplatePartNames.NameFor(new RepeatButton { Command = ScrollBar.PageUpCommand }));
            Assert.Equal("Page down", TemplatePartNames.NameFor(new RepeatButton { Command = ScrollBar.PageDownCommand }));
            Assert.Equal("Line left", TemplatePartNames.NameFor(new RepeatButton { Command = ScrollBar.LineLeftCommand }));
            Assert.Equal("Page right", TemplatePartNames.NameFor(new RepeatButton { Command = ScrollBar.PageRightCommand }));
        });

    /// <summary>
    /// The registered handler names the parts of a laid-out scroll bar, the zero-height page button included, in an
    /// invisible HwndSource (no window is shown, nothing is activated).
    /// </summary>
    [Fact]
    public void Once_registered_the_parts_of_a_laid_out_scroll_bar_get_their_names() =>
        Sta.Run(() =>
        {
            TemplatePartNames.Register();
            var scroll = new ScrollViewer { Height = 50, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = new Border { Height = 500 } };
            using var source = new HwndSource(new HwndSourceParameters("folio-test") { Width = 100, Height = 100, WindowStyle = 0 }) { RootVisual = scroll };
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

            var buttons = new List<RepeatButton>();
            void Collect(DependencyObject node)
            {
                if (node is RepeatButton b) buttons.Add(b);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Collect(VisualTreeHelper.GetChild(node, i));
            }

            Collect(scroll);
            Assert.True(buttons.Count >= 2, $"Expected the scroll bar's buttons, found {buttons.Count}.");
            Assert.All(buttons, b => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(b)), $"Unnamed {b.Name} ({(b.Command as RoutedCommand)?.Name})"));
            Assert.Contains(buttons, b => AutomationProperties.GetName(b) == "Page up"); // zero height at the top
        });

    [Fact]
    public void The_expander_of_a_tree_item_template_is_named_and_other_buttons_are_left_alone() =>
        Sta.Run(() =>
        {
            var item = new TreeViewItem { Header = "docs", Items = { new TreeViewItem { Header = "a.md" } } };
            var tree = new TreeView { Items = { item } };
            tree.ApplyTemplate();
            item.ApplyTemplate();
            var expander = item.Template.FindName("Expander", item) as ToggleButton;
            Assert.NotNull(expander);
            Assert.Equal("Expand or collapse", TemplatePartNames.NameFor(expander));

            Assert.Null(TemplatePartNames.NameFor(new Button { Content = "Save" }));
            Assert.Null(TemplatePartNames.NameFor(new ToggleButton()));
            Assert.Null(TemplatePartNames.NameFor(new RepeatButton { Command = ApplicationCommands.Copy }));
        });
}
