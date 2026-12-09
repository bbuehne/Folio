using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Input;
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
            var host = new Window
            {
                Content = control,
                Width = 400,
                Height = 200,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
            };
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

    private static void RaiseMouseUp(UIElement target, MouseButton button) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
        {
            RoutedEvent = UIElement.MouseUpEvent,
            Source = target,
        });
}
