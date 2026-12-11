using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Services;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Copy as Rich Text pasted into a WPF <see cref="RichTextBox"/> (folio-u6y.3, ADR 0620 to 0622): the page writer's real
/// output for a document with every kind of block (tests/bridge-contract/clipboard/rich-selection.json, kept equal to the
/// writer by Vitest) goes through Core's image resolution and <see cref="WpfClipboard.SetRichTextAsync"/> onto the real
/// clipboard, and a RichTextBox pastes it with headings, lists, the table, the link, code and the picture. The CF_HTML read
/// back from the clipboard still parses with its exact offsets. A RichTextBox pastes RTF (WPF reads XAML, RTF and text only),
/// so this proves the RTF form; Word and Outlook read the HTML form and are not automated here.
/// The test replaces the user's clipboard while it runs; plain text that was on it is put back afterwards.
/// </summary>
public sealed class RichClipboardPasteTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "folio-rich-paste-tests", Guid.NewGuid().ToString("N"));

    public RichClipboardPasteTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "chart.png"), SolidPng(8, 6));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A real, decodable PNG (WPF decodes the picture when it pastes).</summary>
    private static byte[] SolidPng(int width, int height)
    {
        byte[] pixels = Enumerable.Repeat((byte)0x80, width * height * 4).ToArray();
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static ClipboardRichSelectionResult Sample()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "bridge-contract", "clipboard", "rich-selection.json");
        return JsonSerializerRead(File.ReadAllText(path, Encoding.UTF8));
    }

    private static ClipboardRichSelectionResult JsonSerializerRead(string json) =>
        System.Text.Json.JsonSerializer.Deserialize(json, Folio.Core.Bridge.Protocol.BridgeJsonContext.Default.ClipboardRichSelectionResult)
        ?? throw new InvalidDataException("empty sample");

    [Fact]
    public async Task A_rich_text_box_pastes_headings_lists_table_link_code_and_the_picture()
    {
        ClipboardRichSelectionResult sample = Sample();
        string host = new Uri(sample.Images.Single().Url).Host;
        RichClipboardContent content = await RichClipboard.BuildAsync(
            sample, new RichClipboardSources(_folder, host, RemoteAllowed: false), new Uri(Path.Combine(_folder, "notes.md")), TestContext.Current.CancellationToken);
        Assert.Equal((1, 1, 0), (content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing));

        Sta.Run(() =>
        {
            string? previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            try
            {
                new WpfClipboard().SetRichTextAsync(new ClipboardRichText(content.CfHtml, content.Rtf, content.Text)).GetAwaiter().GetResult();

                // What other programs read: the three formats, the CF_HTML bytes exact.
                IDataObject data = Clipboard.GetDataObject()!;
                Assert.True(data.GetDataPresent(DataFormats.Html));
                Assert.True(data.GetDataPresent(DataFormats.Rtf));
                Assert.Equal(content.Text, Clipboard.GetText());
                byte[] html = data.GetData(DataFormats.Html, autoConvert: false) switch
                {
                    MemoryStream stream => stream.ToArray(),
                    string text => Encoding.UTF8.GetBytes(text),
                    var other => throw new InvalidDataException($"HTML Format read back as {other?.GetType().Name ?? "null"}"),
                };
                CfHtmlDocument parsed = CfHtml.Parse(html);
                Assert.Equal(content.Html, parsed.Fragment);
                Assert.Contains(new Uri(Path.Combine(_folder, "images", "chart.png")).AbsoluteUri, parsed.Fragment, StringComparison.Ordinal);

                var box = new RichTextBox();
                box.Document.Blocks.Clear();
                box.Paste();
                FlowDocument document = box.Document;
                List<TextElement> elements = Descendants(document).ToList();

                Paragraph heading = elements.OfType<Paragraph>().First(p => Text(p).Contains("Rich copy ü", StringComparison.Ordinal));
                Run headingRun = Descendants(heading).OfType<Run>().First(r => r.Text.Contains("Rich", StringComparison.Ordinal));
                Assert.Equal(FontWeights.Bold, headingRun.FontWeight);
                Assert.True(headingRun.FontSize > 20, $"heading font size {headingRun.FontSize}");

                List[] lists = elements.OfType<List>().ToArray();
                Assert.Contains(lists, l => l.MarkerStyle == TextMarkerStyle.Disc && l.ListItems.Any(i => Text(i).Contains("one", StringComparison.Ordinal)));
                Assert.Contains(lists, l => l.MarkerStyle == TextMarkerStyle.Decimal && l.ListItems.Count == 2 && Text(l).Contains("second", StringComparison.Ordinal));
                Assert.Contains(lists, l => Text(l).Contains("nested", StringComparison.Ordinal) && l.Parent is ListItem); // nested a level down

                Table table = Assert.Single(elements.OfType<Table>());
                TableRow[] rows = table.RowGroups.SelectMany(g => g.Rows).ToArray();
                Assert.Equal(2, rows.Length);
                Assert.Equal(["Name", "Value"], rows[0].Cells.Select(c => Text(c).Trim()));
                Assert.Equal(["a", "1"], rows[1].Cells.Select(c => Text(c).Trim()));

                Hyperlink link = Assert.Single(elements.OfType<Hyperlink>());
                Assert.Equal(new Uri("https://example.com/a?b=1&c=2"), link.NavigateUri);
                Assert.Equal("link", Text(link));

                Assert.Contains(elements.OfType<Run>(), r => r.Text.Contains("const", StringComparison.Ordinal) && r.FontFamily.Source.Contains("Consolas", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(elements.OfType<Paragraph>(), p => Text(p).Contains("quoted", StringComparison.Ordinal));

                InlineUIContainer picture = Assert.Single(elements.OfType<InlineUIContainer>());
                Image image = Assert.IsType<Image>(picture.Child);
                Assert.NotNull(image.Source);
                Assert.Equal(8, ((BitmapSource)image.Source).PixelWidth);
            }
            finally
            {
                if (previous is not null)
                {
                    Clipboard.SetDataObject(previous, copy: true);
                }
            }
        });
    }

    private static IEnumerable<TextElement> Descendants(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is TextElement element)
            {
                yield return element;
                foreach (TextElement nested in Descendants(element))
                {
                    yield return nested;
                }
            }
        }
    }

    private static string Text(TextElement element) => new System.Windows.Documents.TextRange(element.ContentStart, element.ContentEnd).Text;
}
