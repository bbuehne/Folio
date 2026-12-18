using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Input;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.ViewModels;
using Xunit;

namespace Folio.App.Wpf.Tests;

public sealed class DocumentTabControlTests
{
    [Fact]
    public void Middle_click_on_a_tab_runs_the_close_command_for_that_tab_and_other_buttons_do_not()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            DocumentTabViewModel second = window.NewDocument();
            var closed = new List<DocumentTabViewModel>();

            var control = new DocumentTabControl
            {
                ItemsSource = window.Tabs,
                CloseTabCommand = new DelegateCommand<DocumentTabViewModel>(tab =>
                {
                    closed.Add(tab);
                    return Task.CompletedTask;
                }),
            };
            var host = TestWindows.MakeNonActivating(new Window
            {
                Content = control,
                Width = 400,
                Height = 200,
            });
            host.Show();
            try
            {
                control.UpdateLayout();
                var firstItem = (TabItem)control.ItemContainerGenerator.ContainerFromItem(first);
                var secondItem = (TabItem)control.ItemContainerGenerator.ContainerFromItem(second);

                Assert.Equal("DocumentTab", AutomationProperties.GetAutomationId(firstItem));
                Assert.Equal("Untitled-1", AutomationProperties.GetName(firstItem));
                Assert.Equal("Untitled-2", AutomationProperties.GetName(secondItem));

                RaiseMouseUp(secondItem, MouseButton.Left);
                Assert.Empty(closed);

                RaiseMouseUp(secondItem, MouseButton.Middle);
                Assert.Equal([second], closed);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void A_tab_shows_its_full_path_as_tool_tip_and_help_text_and_unsaved_document_when_untitled()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel untitled = window.NewDocument();

            var control = new DocumentTabControl { ItemsSource = window.Tabs };
            var host = TestWindows.MakeNonActivating(new Window { Content = control, Width = 400, Height = 200 });
            host.Show();
            try
            {
                control.UpdateLayout();
                var item = (TabItem)control.ItemContainerGenerator.ContainerFromItem(untitled);

                Assert.Equal("Unsaved document", item.ToolTip);
                Assert.Equal("Unsaved document. Live: changes on disk show automatically", AutomationProperties.GetHelpText(item)); // path, then the watch mode (ADR 0838)
            }
            finally
            {
                host.Close();
            }
        });
    }

    private static void RaiseMouseUp(UIElement target, MouseButton button) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
        {
            RoutedEvent = UIElement.MouseUpEvent,
            Source = target,
        });
}
