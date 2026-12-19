using System.IO;
using System.Xml.Linq;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Inbox panel's answer to an item Claude went ahead on (folio-ltg.14), from its XAML without a window: what Claude assumed is
/// plain read-only text beside the answer box; Send asks first in a named <c>Region</c> (panels and borders are invisible to UI
/// Automation) that is announced as it appears; its two buttons have names and are bound to the model's two commands, and nothing
/// else in the panel sends a correction.
/// </summary>
public sealed class InboxPanelCorrectionTests
{
    private static XDocument Panel() => XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml"));

    private static string? Attr(XElement e, string localName) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value;

    private static XElement ById(XDocument doc, string id) =>
        doc.Descendants().Single(e => Attr(e, "AutomationProperties.AutomationId") == id);

    [Fact]
    public void What_Claude_assumed_is_plain_read_only_text_beside_the_answer_box()
    {
        XDocument doc = Panel();
        XElement assumption = ById(doc, "InboxItemAssumption");
        Assert.Equal("TextBox", assumption.Name.LocalName);
        Assert.Equal("{StaticResource SessionText}", Attr(assumption, "Style")); // read-only, never a link
        Assert.Equal("{Binding AssumptionText, Mode=OneWay}", Attr(assumption, "Text"));
        Assert.Equal("What Claude assumed", Attr(assumption, "AutomationProperties.Name"));
        Assert.StartsWith("{Binding IsAssumed", Attr(assumption, "Visibility"), StringComparison.Ordinal);

        // Right before the answer box, in the same item.
        XElement next = Assert.IsType<XElement>(assumption.NextNode);
        Assert.Equal("InboxAnswer", Attr(next, "AutomationProperties.AutomationId"));
    }

    [Fact]
    public void The_confirm_step_is_a_named_live_region_announced_as_it_appears()
    {
        XElement confirm = ById(Panel(), "InboxCorrectionConfirm");
        Assert.Equal("Region", confirm.Name.LocalName);
        Assert.Equal("{Binding CorrectionPrompt}", Attr(confirm, "AutomationProperties.Name"));
        Assert.Equal("Assertive", Attr(confirm, "AutomationProperties.LiveSetting"));
        Assert.Equal("{Binding IsConfirmingCorrection}", Attr(confirm, "AnnounceWhen"));
        Assert.StartsWith("{Binding IsConfirmingCorrection", Attr(confirm, "Visibility"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_confirm_buttons_are_named_and_only_they_use_the_correction_commands()
    {
        XDocument doc = Panel();
        XElement confirm = ById(doc, "InboxCorrectionConfirm");

        XElement send = ById(doc, "InboxSendCorrection");
        Assert.Contains(send, confirm.Descendants());
        Assert.Equal("Send as a correction", Attr(send, "Content"));
        Assert.Equal("{Binding SendAsCorrectionCommand}", Attr(send, "Command"));
        Assert.Equal("{Binding Title, StringFormat='Send as a correction to {0}'}", Attr(send, "AutomationProperties.Name"));

        XElement notYet = ById(doc, "InboxNotYet");
        Assert.Contains(notYet, confirm.Descendants());
        Assert.Equal("Not yet", Attr(notYet, "Content"));
        Assert.Equal("{Binding NotYetCommand}", Attr(notYet, "Command"));
        Assert.NotNull(Attr(notYet, "AutomationProperties.Name"));

        // Nothing else (a key, another button) sends a correction; Ctrl+Enter runs only Send, which asks.
        Assert.Single(doc.Descendants(), e => Attr(e, "Command") == "{Binding SendAsCorrectionCommand}");
        string codeBehind = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml.cs"));
        Assert.DoesNotContain("SendAsCorrection", codeBehind, StringComparison.Ordinal);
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
}
