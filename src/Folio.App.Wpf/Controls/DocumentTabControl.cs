using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Folio.ViewModels;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The document tab strip. A <see cref="TabControl"/> whose generated <see cref="TabItem"/>s get UI Automation
/// identity (AutomationId "DocumentTab", Name = tab title, HelpText = full path) and close on middle click.
/// Done here rather than with an ItemContainerStyle so the containers keep the Fluent theme's own TabItem style
/// across theme switches.
/// </summary>
public sealed class DocumentTabControl : TabControl
{
    /// <summary>Runs when a tab is middle-clicked or its close button is pressed; the parameter is the tab view model.</summary>
    public static readonly DependencyProperty CloseTabCommandProperty = DependencyProperty.Register(
        nameof(CloseTabCommand), typeof(ICommand), typeof(DocumentTabControl));

    public ICommand? CloseTabCommand
    {
        get => (ICommand?)GetValue(CloseTabCommandProperty);
        set => SetValue(CloseTabCommandProperty, value);
    }

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is not TabItem tabItem || item is not DocumentTabViewModel)
        {
            return;
        }

        AutomationProperties.SetAutomationId(tabItem, "DocumentTab");
        tabItem.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(DocumentTabViewModel.Title)));
        tabItem.SetBinding(AutomationProperties.HelpTextProperty, new Binding(nameof(DocumentTabViewModel.FilePath)));
        tabItem.SetBinding(ToolTipProperty, new Binding(nameof(DocumentTabViewModel.FilePath)));
        tabItem.MouseUp -= OnTabMouseUp;
        tabItem.MouseUp += OnTabMouseUp;
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        if (element is TabItem tabItem)
        {
            tabItem.MouseUp -= OnTabMouseUp;
        }

        base.ClearContainerForItemOverride(element, item);
    }

    private void OnTabMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is TabItem { DataContext: DocumentTabViewModel tab } &&
            CloseTabCommand is { } command && command.CanExecute(tab))
        {
            e.Handled = true;
            command.Execute(tab);
        }
    }
}
