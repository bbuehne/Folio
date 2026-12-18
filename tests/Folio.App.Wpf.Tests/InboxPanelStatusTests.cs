using System.IO;
using System.Xml.Linq;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Inbox panel's status area (owner answer q5, folio-ltg.11), from its XAML without a window: the labelled gap is gone; the
/// status is a named <c>Region</c> (panels and borders are invisible to UI Automation) whose name is the whole status line; the
/// state is a word with a decorative icon per state; the last report is collapsed by default and shown as plain read-only text.
/// </summary>
public sealed class InboxPanelStatusTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Panel() => XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "InboxPanel.xaml"));

    private static string? Attr(XElement e, string localName) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value;

    private static XElement ById(XDocument doc, string id) =>
        doc.Descendants().Single(e => Attr(e, "AutomationProperties.AutomationId") == id);

    [Fact]
    public void The_status_gap_is_replaced_by_a_named_status_region()
    {
        XDocument doc = Panel();
        Assert.DoesNotContain(doc.Descendants(), e => Attr(e, "AutomationProperties.AutomationId") == "InboxSessionStatusGap");
        Assert.DoesNotContain("not sent by sessions yet", doc.ToString(), StringComparison.Ordinal);

        XElement status = ById(doc, "InboxSessionStatus");
        Assert.Equal("Region", status.Name.LocalName);
        Assert.Equal("{Binding StatusAccessibleText}", Attr(status, "AutomationProperties.Name"));

        // The word is shown and bound; the icon is decorative (no automation id or name of its own: the Region's name and the
        // word carry the state).
        Assert.Equal("{Binding StateText}", Attr(ById(doc, "InboxSessionState"), "Text"));
        XElement icon = status.Descendants().Single(e => (string?)e.Attribute(Xaml + "Name") == "StateIcon");
        Assert.Null(Attr(icon, "AutomationProperties.AutomationId"));
        Assert.Null(Attr(icon, "AutomationProperties.Name"));
        Assert.Equal("{Binding StatusAsOfText}", Attr(ById(doc, "InboxSessionStatusAsOf"), "Text"));
    }

    [Fact]
    public void Every_state_has_its_own_icon()
    {
        XDocument doc = Panel();
        var iconByState = doc.Descendants(Wpf + "DataTrigger")
            .Where(t => Attr(t, "Binding") == "{Binding State}")
            .ToDictionary(
                t => Attr(t, "Value")!,
                t => t.Elements(Wpf + "Setter").Single(s => Attr(s, "TargetName") == "StateIcon" && Attr(s, "Property") == "Text").Attribute("Value")!.Value);

        Assert.Equal(["Idle", "WaitingOnYou", "Working"], iconByState.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(3, iconByState.Values.Distinct().Count());
    }

    [Fact]
    public void The_last_report_is_collapsed_by_default_and_plain_read_only_text()
    {
        XDocument doc = Panel();
        XElement report = ById(doc, "InboxSessionReport");
        Assert.Equal("Expander", report.Name.LocalName);
        Assert.Equal("False", Attr(report, "IsExpanded"));
        Assert.Equal("{Binding ReportHeader}", Attr(report, "Header"));
        Assert.StartsWith("{Binding HasReport", Attr(report, "Visibility"), StringComparison.Ordinal);

        XElement text = ById(doc, "InboxSessionReportText");
        Assert.Equal("TextBox", text.Name.LocalName);
        Assert.Equal("{StaticResource SessionText}", Attr(text, "Style")); // read-only, no caret, not a tab stop, never a link
        Assert.Equal("{Binding Report, Mode=OneWay}", Attr(text, "Text"));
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
