using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The live Markdown preview in the real Folio.exe (folio-7aq.14): switching a tab to Rendered shows the rendered
/// document in the tab's page. No keystrokes are sent (ADR 0072); the app runs in no-activate mode (ADR 0114).
/// The page content is found with the bounded <see cref="FolioApp.WaitForPageElementText"/> (folio-72m.35).
/// </summary>
public class PreviewTests
{
    [Fact]
    public void Rendered_mode_shows_the_rendered_Markdown_in_the_preview_pane()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }"""); // the test switches from Raw (the default is rendered, ADR 0733)
        string file = workspace.CopyFixture("markdown", "kitchen-sink.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "kitchen-sink.md");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement heading = FolioApp.WaitForPageElementText(host, "folio-preview", "CommonMark basics");
        Assert.Equal("CommonMark basics", heading.Name);

        // Showing a preview never writes the file.
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A document with a remote image shows the remote-content bar (folio-7aq.5, ADR 0234), and its relative image is
    /// served from the document's folder (ADR 0233). The Load button is only looked at, never pressed: pressing it would
    /// let the image request reach the network.
    /// </summary>
    [Fact]
    public void A_remote_image_shows_the_remote_content_bar_and_relative_images_load()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "relative-links-images.md");
        Directory.CreateDirectory(Path.Combine(workspace.Root, "images"));
        workspace.CopyFixture(Path.Combine("markdown", "images"), "sample.png", Path.Combine("images", "sample.png"));
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "relative-links-images.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement load = FolioApp.WaitForPageElementText(host, "folio-preview", "Load for this document");
        Assert.False(load.IsOffscreen);
        FolioApp.WaitForPageElementText(host, "folio-preview", "Remote content is blocked (1 remote image).");

        // The 64x64 sample loads; the image the fixture leaves missing on purpose shows its one-line alt text. Comparing
        // the two in the same page keeps the check independent of the display scale.
        AutomationElement loaded = FolioApp.WaitForPageElementText(host, "folio-preview", "Local sample");
        AutomationElement missing = FolioApp.WaitForPageElementText(host, "folio-preview", "Spaced");
        bool grown = FlaUI.Core.Tools.Retry.WhileFalse(
            () => loaded.BoundingRectangle.Height > 1.8 * missing.BoundingRectangle.Height,
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(grown, $"The relative image did not load: {loaded.BoundingRectangle} vs the missing one {missing.BoundingRectangle}.");
    }

    /// <summary>
    /// A Markdown file with math shows KaTeX formulas in Rendered (folio-7aq.6): an inline formula is an image whose
    /// accessible name is its TeX source, and a display formula is shown too.
    /// </summary>
    [Fact]
    public void Rendered_mode_shows_math_formulas_rendered_by_KaTeX()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "math.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "math.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement inline = FolioApp.WaitForPageElementText(host, "folio-preview", @"e^{i\pi} + 1 = 0");
        Assert.False(inline.IsOffscreen);
        FolioApp.WaitForPageElementText(host, "folio-preview", @"\int_{-\infty}^{\infty} e^{-x^2}\,dx = \sqrt{\pi}");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A Vega-Lite fence shows a chart in Rendered (folio-7aq.8): the chart is SVG, so the accessibility tree exposes its axis title
    /// and data labels. The file is never written.
    /// </summary>
    [Fact]
    public void Rendered_mode_shows_a_Vega_Lite_chart_with_its_axis_title_exposed()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "chart.md");
        File.WriteAllText(
            file,
            "# Chart\n\n```vega-lite\n" +
            "{\"data\":{\"values\":[{\"region\":\"North\",\"sales\":28},{\"region\":\"South\",\"sales\":55}]}," +
            "\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"region\",\"type\":\"nominal\",\"title\":\"Sales region\"}," +
            "\"y\":{\"field\":\"sales\",\"type\":\"quantitative\"}}}\n```\n");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "chart.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        // Chromium exposes Vega's ARIA labels (not the bare SVG text nodes): each bar is an image named after its datum,
        // with the axis title as the field name, and the axes are images whose names start "X-axis titled 'Sales region'".
        AutomationElement bar = FolioApp.WaitForPageElementText(host, "folio-preview", "Sales region: North; sales: 28");
        Assert.False(bar.IsOffscreen);
        FolioApp.WaitForPageElementText(host, "folio-preview", "Sales region: South; sales: 55");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A GeoJSON fence shows a map in Rendered (folio-7aq.9, ADR 0330): the map is one SVG image whose accessible name
    /// says what it shows (feature counts and names), so UI Automation can find and read it. The file is never written.
    /// </summary>
    [Fact]
    public void Rendered_mode_shows_a_GeoJSON_map_as_a_named_image()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "geojson.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "geojson.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement map = FolioApp.WaitForPageElementText(host, "folio-preview", "Map of 3 features: 1 area, 1 line, 1 point. Dallas; A rough box; A line");
        Assert.False(map.IsOffscreen);

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A Markdown file with Mermaid diagrams shows them in Rendered (folio-7aq.7, ADR 0290): flowchart labels are
    /// real SVG text in the page, exposed to UI Automation (the diagram's source is hidden once it is drawn).
    /// </summary>
    [Fact]
    public void Rendered_mode_shows_Mermaid_diagrams_with_their_labels_as_text()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "mermaid.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "mermaid.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        // Since Mermaid 13 (ADR 0883) a line of a label is one text, so UI Automation reads it whole (before, each word
        // was its own text node): look for an edge label and a node label of two words.
        AutomationElement edge = FolioApp.WaitForPageElementText(host, "folio-preview", "yes");
        Assert.False(edge.IsOffscreen);
        FolioApp.WaitForPageElementText(host, "folio-preview", "Show banner");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>A CSV tab in Rendered shows the table view (folio-7aq.17): a header cell and a quoted cell with a comma.</summary>
    [Fact]
    public void Rendered_mode_shows_a_CSV_file_as_a_table_with_a_header_cell()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("data", "sample.csv");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "sample.csv");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement header = FolioApp.WaitForPageElementText(host, "folio-preview", "city");
        Assert.Equal("city", header.Name);
        // A quoted cell with a comma is one cell.
        FolioApp.WaitForPageElementText(host, "folio-preview", "Smith, John");

        // Sorting is a view operation: showing and using the table never writes the file.
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>A .log tab opens as rows (folio-d64.8, ADR 0874), and a line another program adds becomes a row without a reload by hand.</summary>
    [Fact]
    public void A_log_opens_as_rows_and_shows_a_line_that_is_added()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("workspace", "server.log");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "server.log");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Filter the log");

        File.AppendAllText(file, "smoketest-added-line" + Environment.NewLine);
        byte[] after = File.ReadAllBytes(file);
        AutomationElement added = FolioApp.WaitForPageElementText(host, "folio-preview", "smoketest-added-line");
        Assert.False(added.IsOffscreen); // Follow end is on for logs: the end is in view

        Assert.Equal(after, File.ReadAllBytes(file)); // Folio itself wrote nothing
    }

    /// <summary>A notebook opens as cells (folio-d64.9, ADR 0875), and the file stays as it is.</summary>
    [Fact]
    public void A_notebook_opens_as_rendered_cells()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("data", "sample.ipynb");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "sample.ipynb");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Sample notebook");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>An image opens as a picture with its size, and a rewritten file is shown without a reload by hand (folio-d64.9, ADR 0875).</summary>
    [Fact]
    public void An_image_opens_with_its_size_and_follows_the_file()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("images", "picture.png");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(window, "picture.png"));
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageControl(host, "folio-preview", ControlType.Image, "picture.png, 320 × 200 pixels");
        FolioApp.WaitForStatus(window, "StatusReadOnly");
        Assert.False(FolioApp.HasVisibleChild(tab, "ReadOnlyBanner"), "a bar without a message must not be shown"); // folio-n6bs

        string other = workspace.CopyFixture(Path.Combine("markdown", "images"), "sample.png");
        byte[] next = File.ReadAllBytes(other);
        File.WriteAllBytes(file, next);
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(next.AsSpan(16));
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(next.AsSpan(20));
        FolioApp.WaitForPageControl(host, "folio-preview", ControlType.Image, $"picture.png, {width} × {height} pixels");

        Assert.Equal(next, File.ReadAllBytes(file)); // Folio itself wrote nothing
    }
}
