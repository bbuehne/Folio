using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The isolated HTML view in the real Folio.exe (SPEC 5.6; folio-7kw.6, ADR 0406): an HTML file switched to Rendered shows its
/// page through UIA, scripts run by default, and the "Disable scripts" toggle reloads it without them. No keystrokes are sent
/// (ADR 0072): the menu and the toggle are invoked through their UIA patterns; the app runs in no-activate mode (ADR 0114).
/// </summary>
public class HtmlPreviewUiTests
{
    private const string ScriptsRan = "Scripts ran: JavaScript is enabled";
    private const string ScriptsDidNotRun = "Scripts did NOT run (script-disabled state)";

    [Fact]
    public void Rendered_HTML_shows_the_page_and_disable_scripts_reloads_it_without_scripts()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("html", "scripted.html");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "scripted.html");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement page = WaitForHtmlPart(window, "HtmlRenderedView");
        Assert.Equal("Rendered HTML document", page.Name);
        WaitForPageText(page, ScriptsRan);

        CheckBox toggle = WaitForHtmlPart(window, "HtmlDisableScripts").AsCheckBox();
        Assert.Equal(ToggleState.Off, toggle.ToggleState);
        toggle.Toggle();
        Assert.Equal(ToggleState.On, toggle.ToggleState);
        WaitForPageText(WaitForHtmlPart(window, "HtmlRenderedView"), ScriptsDidNotRun);

        toggle.Toggle();
        WaitForPageText(WaitForHtmlPart(window, "HtmlRenderedView"), ScriptsRan);

        // Showing and reloading the rendered view never writes the file.
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>The divider between the source and the page in Split (folio-7kw.10, ADR 0877), moved through its UIA value: no mouse, no keys.</summary>
    [Fact]
    public void In_split_the_divider_shares_the_width_and_keeps_its_place_while_the_tab_shows_another_view()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("html", "scripted.html");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "scripted.html");
        FolioApp.InvokeMenu(window, "Menu_View", "view.split");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");

        AutomationElement divider = WaitForHtmlPart(window, "SplitDivider");
        AutomationElement page = WaitForHtmlPart(window, "HtmlRenderedView");
        Assert.Equal("Resize editor and preview", divider.Name);
        Assert.Equal(50, divider.Patterns.RangeValue.Pattern.Value.Value);
        int before = page.BoundingRectangle.Width;

        divider.Patterns.RangeValue.Pattern.SetValue(25);
        Assert.True(
            Retry.WhileFalse(() => page.BoundingRectangle.Width > before * 1.4, FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result,
            $"the page was {before} px wide and is {page.BoundingRectangle.Width} px");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        FolioApp.InvokeMenu(window, "Menu_View", "view.split");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
        Assert.Equal(25, WaitForHtmlPart(window, "SplitDivider").Patterns.RangeValue.Pattern.Value.Value);
    }

    /// <summary>
    /// A link to a web site shows the link prompt with its site and address (ADR 0857). The test only ever cancels it, so no browser
    /// opens. The link and the buttons are invoked through UIA patterns; the prompt takes no focus in no-activate mode.
    /// </summary>
    [Fact]
    public void A_web_link_shows_where_it_goes_and_cancel_opens_nothing()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture(Path.Combine("html", "isolation"), "navigation.html");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "navigation.html");
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement page = WaitForHtmlPart(window, "HtmlRenderedView");
        AutomationElement? link = Retry.WhileNull(
            () => page.FindFirstDescendant(cf => cf.ByControlType(ControlType.Hyperlink).And(cf.ByName("External link (system browser)"))),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        Assert.NotNull(link);
        link.Patterns.Invoke.Pattern.Invoke();

        Window dialog = FolioApp.WaitForDialog(window, "ShellDialog");
        Assert.Equal("Open this link?", dialog.Title);
        FolioApp.AssertNoActivateStyle(dialog);
        Assert.Equal("https://example.com", FolioApp.Find(dialog, "DialogAddressHeading").Name);
        Assert.Equal("https://example.com/folio-external-link", FolioApp.Find(dialog, "DialogAddress").AsTextBox().Text);
        Assert.Equal("Always open links to https://example.com", FolioApp.Find(dialog, "AlwaysOpenLinkButton").Name);
        FolioApp.Find(dialog, "CancelButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => FolioApp.TryDialog(window, "ShellDialog") is not null, FolioApp.Timeout).Result, "the prompt must close");
        Assert.False(File.Exists(workspace.SettingsFile) && File.ReadAllText(workspace.SettingsFile).Contains("example.com", StringComparison.Ordinal));
    }

    /// <summary>
    /// A part of the selected tab's HTML view, found children-only below the EditorHost without entering any Chromium window
    /// (the editor page's Monaco tree must never be searched, folio-72m.35).
    /// </summary>
    private static AutomationElement WaitForHtmlPart(Window window, string automationId)
    {
        AutomationElement? found = Retry.WhileNull(
            () => FolioApp.TryEditorHost(window) is { } host ? FindChildDeep(host, automationId, depth: 5) : null,
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new TimeoutException($"No '{automationId}' appeared in the HTML view.");
    }

    private static AutomationElement? FindChildDeep(AutomationElement root, string automationId, int depth)
    {
        if (depth == 0)
        {
            return null;
        }

        foreach (AutomationElement child in root.FindAllChildren())
        {
            if (child.Properties.AutomationId.ValueOrDefault == automationId)
            {
                return child;
            }

            string? className = child.Properties.ClassName.ValueOrDefault;
            if (className is not null && className.StartsWith("Chrome", StringComparison.Ordinal))
            {
                continue;
            }

            if (FindChildDeep(child, automationId, depth - 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Text inside the user page (a small fixture with no editor, so a descendant search below the view's host is bounded).</summary>
    private static AutomationElement WaitForPageText(AutomationElement pageHost, string name)
    {
        AutomationElement? found = Retry.WhileNull(
            () => pageHost.FindFirstDescendant(cf => cf.ByName(name)),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new TimeoutException($"'{name}' did not appear in the rendered HTML.");
    }
}
