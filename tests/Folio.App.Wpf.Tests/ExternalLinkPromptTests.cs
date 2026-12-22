using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Folio.App.Wpf.Dialogs;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>Tests that switch the shell's no-activate mode, a process-wide setting, run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NoActivateCollection
{
    public const string Name = "No-activate mode";
}

/// <summary>
/// The link prompt's window (folio-yzu.5, ADR 0857): what it shows, that Cancel is the default, that the other buttons cannot be
/// pressed by accident, and that it takes no focus in no-activate mode. The real dialog is shown modally on the test monitor.
/// </summary>
[Collection(NoActivateCollection.Name)]
public sealed class ExternalLinkPromptTests
{
    private const string Address = "https://my_site.example:8443/a?text=one%20two";

    /// <summary>Shows the prompt for <paramref name="uri"/>, runs <paramref name="look"/> once it is on screen, and returns the answer.</summary>
    private static ExternalLinkChoice Ask(string uri, Action<ShellDialog> look)
    {
        ExternalLinkChoice choice = default;
        Exception? failure = null;
        Sta.Run(() =>
        {
            ShellActivation.Configure(noActivate: true, Environment.GetEnvironmentVariable("FOLIO_TEST_MONITOR"));
            EventHandler<ShellDialog> loaded = (_, dialog) => dialog.ContentRendered += (_, _) =>
            {
                try
                {
                    look(dialog);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    dialog.Dismiss();
                }
            };
            ShellDialog.DialogLoaded += loaded;
            try
            {
                choice = ExternalLinkPrompt.Show(null, new ExternalLinkRequest(ExternalLink.From(new Uri(uri))!, "notes.html"));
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

        return choice;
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

    private static T ById<T>(DependencyObject root, string id) where T : DependencyObject =>
        All<T>(root).Single(e => AutomationProperties.GetAutomationId(e) == id);

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>Runs <paramref name="then"/> when <paramref name="button"/> becomes enabled.</summary>
    private static void WhenEnabled(Button button, Action then) => button.IsEnabledChanged += (_, _) => then();

    [Fact]
    public void It_shows_the_site_and_the_whole_address_and_cancel_is_the_default()
    {
        ExternalLinkChoice choice = Ask(Address, dialog =>
        {
            Assert.Equal("https://my_site.example:8443", ById<TextBlock>(dialog, "DialogAddressHeading").Text);
            TextBox box = ById<TextBox>(dialog, "DialogAddress");
            Assert.Equal(Address, box.Text);
            Assert.True(box.IsReadOnly);
            Assert.True(box.IsTabStop); // reachable to select and copy
            Assert.Equal("Full address", AutomationProperties.GetName(box));
            Assert.Contains("notes.html", ById<TextBlock>(dialog, "DialogMessage").Text, StringComparison.Ordinal);

            Button cancel = ById<Button>(dialog, "CancelButton");
            Assert.True(cancel.IsDefault);
            Assert.True(cancel.IsCancel);
            foreach (string id in new[] { "OpenLinkButton", "AlwaysOpenLinkButton" })
            {
                Button button = ById<Button>(dialog, id);
                Assert.False(button.IsDefault);
                Assert.False(button.IsEnabled); // not yet: a click meant for the page does nothing
                Assert.Empty(All<AccessText>(button)); // no letter presses it
            }

            Assert.Equal("Always open links to https://my_site.example:8443",
                UIElementAutomationPeer.CreatePeerForElement(ById<Button>(dialog, "AlwaysOpenLinkButton")).GetName());
            Assert.False(dialog.IsActive);
            Assert.False(TestWindows.ForegroundIsOurs());
            dialog.Dismiss();
        });
        Assert.Equal(ExternalLinkChoice.Cancel, choice);
    }

    [Theory]
    [InlineData("OpenLinkButton", ExternalLinkChoice.Open)]
    [InlineData("AlwaysOpenLinkButton", ExternalLinkChoice.AlwaysOpenSite)]
    public void After_a_moment_the_other_buttons_answer(string id, ExternalLinkChoice expected) =>
        Assert.Equal(expected, Ask(Address, dialog =>
        {
            Button button = ById<Button>(dialog, id);
            WhenEnabled(button, () => Press(button));
        }));

    [Fact]
    public void A_mail_link_offers_no_always_and_names_the_recipient() =>
        Assert.Equal(ExternalLinkChoice.Cancel, Ask("mailto:a@example.com?body=x", dialog =>
        {
            Assert.Equal("a@example.com", ById<TextBlock>(dialog, "DialogAddressHeading").Text);
            Assert.DoesNotContain(All<Button>(dialog), b => AutomationProperties.GetAutomationId(b) == "AlwaysOpenLinkButton");
            Press(ById<Button>(dialog, "CancelButton"));
        }));

    [Fact]
    public void A_very_long_address_scrolls_inside_the_dialog() =>
        Ask("https://example.com/?" + new string('a', 20_000), dialog =>
        {
            Assert.InRange(ById<TextBox>(dialog, "DialogAddress").ActualHeight, 40, 140);
            Assert.InRange(dialog.ActualHeight, 100, 700);
            Assert.InRange(dialog.ActualWidth, 200, 600);
            dialog.Dismiss();
        });
}
