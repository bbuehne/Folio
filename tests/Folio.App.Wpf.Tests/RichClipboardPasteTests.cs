using System.IO;
using System.Runtime.InteropServices;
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

                // What other programs read: the three formats, the CF_HTML bytes exact. Read through the Win32 clipboard, which
                // retries while another program has it open: with Windows clipboard history on, its service opens the
                // clipboard right after every change, and WPF's GetText then returned "" instead of failing (seen 2 of 4 runs).
                Assert.NotEmpty(NativeClipboard.ReadFormat("Rich Text Format"));
                Assert.Equal(content.Text, NativeClipboard.ReadUnicodeText());
                // Read the raw bytes the way Word and Outlook do. WPF's own GetData hands "HTML Format" back as a string it
                // decoded itself, which does not keep the UTF-8 bytes (1819 bytes back for 1820 written), so its offsets
                // cannot be checked through it.
                byte[] html = NativeClipboard.ReadFormat("HTML Format");
                CfHtmlDocument parsed = CfHtml.Parse(html);
                Assert.Equal(content.Html, parsed.Fragment);
                Assert.Contains(new Uri(Path.Combine(_folder, "images", "chart.png")).AbsoluteUri, parsed.Fragment, StringComparison.Ordinal);

                var box = new RichTextBox();
                box.Document.Blocks.Clear();
                // Paste goes through WPF's clipboard, which can find it held by clipboard history the same way: retry
                // until the box received something (what it must contain is asserted below, unchanged).
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    box.Paste();
                    if (new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd).Text.Trim().Length > 0)
                    {
                        break;
                    }

                    Thread.Sleep(50);
                }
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

    /// <summary>
    /// Copy as Rich Text of an HTML document (folio-u6y.8, ADR 0623): a hostile selection of the isolated view, cleaned by Core,
    /// resolved with the HTML view's folder rules and placed on the real clipboard, pastes into a RichTextBox with its heading,
    /// list, table, link and picture, and nothing of the script, handler, iframe or remote style reaches any format. Replaces the
    /// user's clipboard while it runs (CI and owner runs only).
    /// </summary>
    [Fact]
    public async Task A_rich_text_box_pastes_a_cleaned_html_document_selection()
    {
        string host = Folio.Core.Preview.UserContentHost.HostFor(_folder)!;
        Uri document = Folio.Core.Preview.UserContentHost.DocumentUri(Path.Combine(_folder, "page.html"))!;
        const string selection =
            "<h1 onclick=\"steal()\" style=\"background:url(https://evil.example/t.png)\">Report ü</h1><script>steal()</script>"
            + "<ul><li>one</li><li>two</li></ul><table><tr><th>Name</th><th>Value</th></tr><tr><td>a</td><td>1</td></tr></table>"
            + "<p><a href=\"https://example.com/a?b=1&amp;c=2\" onmouseover=\"x()\">link</a> <a href=\"javascript:x()\">bad</a></p>"
            + "<iframe src=\"https://evil.example/\"></iframe><p><img src=\"images/chart.png\" alt=\"chart\" srcset=\"https://evil.example/2x.png 2x\"></p>";
        ClipboardRichSelectionResult cleaned = HtmlSelectionCleaner.Clean(selection, document, "0123456789abcdef0123456789abcdef");
        RichClipboardContent content = await RichClipboard.BuildAsync(
            cleaned, new RichClipboardSources(_folder, host, RemoteAllowed: false, UserContent: true), new Uri(Path.Combine(_folder, "page.html")),
            TestContext.Current.CancellationToken);
        Assert.Equal((1, 1, 0), (content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing));

        Sta.Run(() =>
        {
            string? previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            try
            {
                new WpfClipboard().SetRichTextAsync(new ClipboardRichText(content.CfHtml, content.Rtf, content.Text)).GetAwaiter().GetResult();
                string html = CfHtml.Parse(NativeClipboard.ReadFormat("HTML Format")).Fragment;
                string rtf = Encoding.ASCII.GetString(NativeClipboard.ReadFormat("Rich Text Format"));
                string text = NativeClipboard.ReadUnicodeText();
                foreach (string form in (string[])[html, rtf, text])
                {
                    Assert.DoesNotContain("steal", form, StringComparison.Ordinal);
                    Assert.DoesNotContain("evil.example", form, StringComparison.Ordinal);
                    Assert.DoesNotContain("javascript", form, StringComparison.OrdinalIgnoreCase);
                }

                var box = new RichTextBox();
                box.Document.Blocks.Clear();
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    box.Paste();
                    if (new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd).Text.Trim().Length > 0)
                    {
                        break;
                    }

                    Thread.Sleep(50);
                }

                List<TextElement> elements = Descendants(box.Document).ToList();
                Assert.Contains(elements.OfType<Paragraph>(), p => Text(p).Contains("Report ü", StringComparison.Ordinal));
                Assert.Contains(elements.OfType<List>(), l => l.ListItems.Count == 2);
                Table table = Assert.Single(elements.OfType<Table>());
                Assert.Equal(2, table.RowGroups.SelectMany(g => g.Rows).Count());
                Hyperlink link = Assert.Single(elements.OfType<Hyperlink>());
                Assert.Equal(new Uri("https://example.com/a?b=1&c=2"), link.NavigateUri);
                InlineUIContainer picture = Assert.Single(elements.OfType<InlineUIContainer>());
                Assert.NotNull(Assert.IsType<Image>(picture.Child).Source);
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

    /// <summary>
    /// Copy as Rich Text pictures (folio-u6y.6, ADR 0621 amendment): an inline formula and a diagram the page offered as pictures,
    /// with PNGs standing in for the shell's capture, go onto the real clipboard; a RichTextBox pastes both as pictures at the
    /// page's size, the CF_HTML carries them as <c>data:</c> URLs with the source as alt text, and the plain text keeps the
    /// source. Replaces the user's clipboard while it runs (CI and owner runs only).
    /// </summary>
    [Fact]
    public async Task A_rich_text_box_pastes_a_formula_and_a_diagram_as_pictures()
    {
        const string Nonce = "0123456789abcdef0123456789abcdef";
        string formula = $"folio-block-picture-{Nonce}-0";
        string diagram = $"folio-block-picture-{Nonce}-1";
        var selection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><p>Area <img src=\"{formula}\" alt=\"$\\pi r^2$\" width=\"30\" height=\"15\" style=\"vertical-align:middle\"> here</p>"
                + $"<div><img src=\"{diagram}\" alt=\"graph TD\" width=\"120\" height=\"60\"></div></div>",
            Text = "Area $\\pi r^2$ here\n\ngraph TD\n",
            Rtf = "{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1{\\fonttbl{\\f0\\fswiss\\fcharset0 Calibri;}{\\f1\\fmodern\\fcharset0 Consolas;}}\\f0\\fs22\n"
                + $"{{\\pard\\plain\\sa120\\fs22 Area {{\\*\\folioblock {formula}}} here\\par}}\n{{\\pard\\plain\\sa120\\fs22 {{\\*\\folioblock {diagram}}}\\par}}\n}}",
            Images = [],
            Blocks =
            [
                new RichClipboardBlock { Token = formula, Kind = "math", Source = "$\\pi r^2$", Display = false, X = 10, Y = 10, Width = 30, Height = 15, PasteWidth = 30, PasteHeight = 15 },
                new RichClipboardBlock { Token = diagram, Kind = "mermaid", Source = "graph TD", Display = true, X = 10, Y = 40, Width = 120, Height = 60, PasteWidth = 120, PasteHeight = 60 },
            ],
            ViewportWidth = 800,
            ViewportHeight = 600,
        };
        RichClipboardContent content = await RichClipboard.BuildAsync(
            selection, new RichClipboardSources(null, null, RemoteAllowed: false), null, [SolidPng(30, 15), SolidPng(120, 60)], TestContext.Current.CancellationToken);
        Assert.Equal((2, 0), (content.BlocksPictured, content.BlocksAsSource));

        Sta.Run(() =>
        {
            string? previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            try
            {
                new WpfClipboard().SetRichTextAsync(new ClipboardRichText(content.CfHtml, content.Rtf, content.Text)).GetAwaiter().GetResult();

                Assert.Equal("Area $\\pi r^2$ here\r\n\r\ngraph TD\r\n", NativeClipboard.ReadUnicodeText());
                CfHtmlDocument parsed = CfHtml.Parse(NativeClipboard.ReadFormat("HTML Format"));
                Assert.Equal(2, parsed.Fragment.Split("src=\"data:image/png;base64,").Length - 1);
                Assert.Contains("alt=\"$\\pi r^2$\"", parsed.Fragment, StringComparison.Ordinal);

                var box = new RichTextBox();
                box.Document.Blocks.Clear();
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    box.Paste();
                    if (Descendants(box.Document).OfType<InlineUIContainer>().Any())
                    {
                        break;
                    }

                    Thread.Sleep(50);
                }

                List<TextElement> elements = Descendants(box.Document).ToList();
                Image[] pictures = [.. elements.OfType<InlineUIContainer>().Select(c => Assert.IsType<Image>(c.Child))];
                Assert.Equal([30, 120], pictures.Select(p => ((BitmapSource)p.Source).PixelWidth));
                Assert.Contains(elements.OfType<Paragraph>(), p => Text(p).Contains("Area", StringComparison.Ordinal) && Text(p).Contains("here", StringComparison.Ordinal));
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

/// <summary>Reads a clipboard format's raw bytes through the Win32 clipboard, as native programs do.</summary>
internal static class NativeClipboard
{
    private const uint UnicodeTextFormat = 13; // CF_UNICODETEXT

    /// <summary>The format's bytes up to its first NUL (CF_HTML is NUL-terminated; the block may be padded).</summary>
    public static byte[] ReadFormat(string format)
    {
        uint id = RegisterClipboardFormat(format);
        if (id == 0)
        {
            throw new InvalidOperationException($"Cannot register clipboard format '{format}'.");
        }

        byte[] bytes = Read(id, format);
        int end = Array.IndexOf(bytes, (byte)0);
        return end < 0 ? bytes : bytes[..end];
    }

    /// <summary>The clipboard's Unicode text up to its terminating NUL.</summary>
    public static string ReadUnicodeText()
    {
        string text = Encoding.Unicode.GetString(Read(UnicodeTextFormat, "CF_UNICODETEXT"));
        int end = text.IndexOf('\0', StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }

    private static byte[] Read(uint id, string format)
    {
        for (int attempt = 0; !OpenClipboard(IntPtr.Zero); attempt++)
        {
            if (attempt == 20)
            {
                throw new IOException("Cannot open the clipboard.");
            }

            Thread.Sleep(50);
        }

        try
        {
            IntPtr handle = GetClipboardData(id);
            if (handle == IntPtr.Zero)
            {
                throw new InvalidDataException($"The clipboard has no '{format}'.");
            }

            IntPtr pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                throw new InvalidDataException($"Cannot lock the clipboard's '{format}'.");
            }

            try
            {
                var bytes = new byte[(int)GlobalSize(handle)];
                Marshal.Copy(pointer, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormat(string format);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr GlobalSize(IntPtr handle);
}
