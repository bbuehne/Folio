using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Folio.App.Wpf.Dialogs;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The unsaved-changes prompt with many files (folio-927.12): the list scrolls and the buttons stay on screen. The real dialog is
/// shown modally on the test monitor, without focus.
/// </summary>
[Collection(NoActivateCollection.Name)]
public sealed class UnsavedChangesDialogTests
{
    /// <summary>Shows the prompt for <paramref name="count"/> files, runs <paramref name="look"/> once it is on screen, then cancels it.</summary>
    private static void Ask(int count, double? screenHeight, Action<ShellDialog> look)
    {
        Exception? failure = null;
        Sta.Run(() =>
        {
            ShellActivation.Configure(noActivate: true, Environment.GetEnvironmentVariable("FOLIO_TEST_MONITOR"));
            EventHandler<ShellDialog> loaded = (_, dialog) =>
            {
                if (screenHeight is { } height)
                {
                    dialog.MaxHeight = height; // as on a screen that small
                }

                dialog.ContentRendered += (_, _) =>
                {
                    try
                    {
                        dialog.UpdateLayout();
                        look(dialog);
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }

                    dialog.Dismiss();
                };
            };
            ShellDialog.DialogLoaded += loaded;
            try
            {
                UnsavedDocument[] documents = [.. Enumerable.Range(1, count).Select(i => new UnsavedDocument($"note{i}.md", $@"C:\docs\note{i}.md"))];
                Task<UnsavedChangesChoice> answer = new DialogService(() => null).PromptUnsavedChangesAsync(documents);
                Assert.Equal(UnsavedChangesChoice.Cancel, answer.GetAwaiter().GetResult());
            }
            finally
            {
                ShellDialog.DialogLoaded -= loaded;
                ShellActivation.Configure(noActivate: false);
            }
        });
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit)
            {
                yield return hit;
            }

            foreach (T deeper in All<T>(child))
            {
                yield return deeper;
            }
        }
    }

    private static void AssertButtonsInside(ShellDialog dialog)
    {
        var content = (FrameworkElement)VisualTreeHelper.GetChild(dialog, 0);
        foreach (string id in new[] { "SaveButton", "DontSaveButton", "CancelButton" })
        {
            Button button = All<Button>(dialog).Single(b => AutomationProperties.GetAutomationId(b) == id);
            Rect bounds = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
            Assert.True(bounds.Height > 0 && bounds.Top >= 0 && bounds.Bottom <= content.ActualHeight, $"{id} is at {bounds} in a window {content.ActualHeight} high");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(300.0)]
    public void With_many_files_the_list_scrolls_and_the_buttons_stay_in_the_window(double? screenHeight) => Ask(200, screenHeight, dialog =>
    {
        Assert.True(dialog.ActualHeight <= (screenHeight ?? 600), $"the dialog is {dialog.ActualHeight} high");
        AssertButtonsInside(dialog);

        ScrollViewer list = All<ScrollViewer>(dialog).Single(s => AutomationProperties.GetAutomationId(s) == "DialogItemsScroller");
        Assert.True(list.ScrollableHeight > 0);
        Assert.True(list.ViewportHeight > 20, $"only {list.ViewportHeight} of the list is visible");
        Assert.True(list.IsTabStop && list.Focusable); // the arrow keys scroll it
        list.ScrollToBottom();
        dialog.UpdateLayout();
        Assert.Equal(list.ScrollableHeight, list.VerticalOffset, 1);
    });

    [Fact]
    public void With_a_few_files_nothing_scrolls() => Ask(3, null, dialog =>
    {
        AssertButtonsInside(dialog);
        ScrollViewer list = All<ScrollViewer>(dialog).Single(s => AutomationProperties.GetAutomationId(s) == "DialogItemsScroller");
        Assert.Equal(0, list.ScrollableHeight);
        Assert.False(list.Focusable); // not a stop on the way to the buttons
    });
}
