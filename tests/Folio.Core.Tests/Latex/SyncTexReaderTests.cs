using System.IO.Compression;
using System.Text;
using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>
/// The SyncTeX reader (folio-7kw.5, ADR 0848) on small hand-made files in the documented format (<c>synctex(5)</c>): forward search
/// (file and line to page and boxes), inverse search (page and point to file and line), <c>\input</c> files, several pages, units
/// and offsets, and malformed or oversized data (refused or skipped, never thrown).
/// </summary>
public sealed class SyncTexReaderTests : IDisposable
{
    // 1 bp = 65781.76 sp. These numbers give round values in points: 4736286 sp = 72 bp.
    private const double Bp = 65781.76;

    private readonly TempDirectory _dir = new();

    public SyncTexReaderTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, "paper", "chapters"));
        File.WriteAllText(MainPath, "main\n");
        File.WriteAllText(ChapterPath, "chapter\n");
        Directory.CreateDirectory(Path.Combine(_dir.Path, "shared"));
        File.WriteAllText(SharedPath, "shared\n");
    }

    public void Dispose() => _dir.Dispose();

    private string Root => Path.Combine(_dir.Path, "paper");

    private string MainPath => Path.Combine(Root, "main.tex");

    private string ChapterPath => Path.Combine(Root, "chapters", "intro.tex");

    private string SharedPath => Path.Combine(_dir.Path, "shared", "macros.tex");

    /// <summary>
    /// Page 1: a vbox holding a paragraph line from main.tex (box line 12, with glue at line 5, a kern at line 6 and math at line 7
    /// inside it), a line from the chapter (line 3, glue at line 2), and a void box from the class file. Page 2: one line from main.tex
    /// line 20.
    /// </summary>
    private string Sample(string? mainName = null, string extraPreamble = "", bool postamble = true, string postScriptum = "") =>
        "SyncTeX Version:1\n"
        + $"Input:1:{mainName ?? MainPath}\n"
        + "Input:2:./chapters/intro\n"
        + "Input:3:/texbundle/article.cls\n"
        + $"Input:4:{SharedPath}\n"
        + "Output:pdf\n"
        + extraPreamble
        + "Magnification:1000\nUnit:1\nX Offset:0\nY Offset:0\n"
        + "Content:\n"
        + "!200\n"
        + "{1\n"
        + "[1,10:4736286,6578176:30000000,40000000,0\n"
        + "(1,12:4736286,5000000:20000000,700000,200000\n"
        + "g1,5:4736286,5000000\n"
        + "k1,6:9000000,=:100000\n"
        + "$1,7:12000000,=\n"
        + "x1,7:12500000,5000000\n"
        + ")\n"
        + "(2,3:4736286,6000000:20000000,700000,200000\n"
        + "g2,2:4736286,6000000\n"
        + ")\n"
        + "h3,1:4736286,7000000:1000000,100000,0\n"
        + "(4,9:4736286,8000000:10000000,700000,200000\n"
        + ")\n"
        + "]\n"
        + "!900\n"
        + "}1\n"
        + "{2\n"
        + "(1,20:4736286,5000000:20000000,700000,200000\n"
        + ")\n"
        + "}2\n"
        + (postamble ? "!1200\nPostamble:\nCount:14\n" : string.Empty)
        + postScriptum;

    private SyncTexReadOptions Options(params string[] projectFiles) => new() { RootDirectory = Root, ProjectFiles = projectFiles };

    private static SyncTexReadResult ReadText(string text, SyncTexReadOptions options) =>
        SyncTexReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)), options);

    private static byte[] Gzip(string text)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text));
        }

        return output.ToArray();
    }

    private SyncTexDocument Document(string? text = null, SyncTexReadOptions? options = null)
    {
        SyncTexReadResult result = ReadText(text ?? Sample(), options ?? Options());
        Assert.True(result.Document is not null, result.Problem);
        return result.Document!;
    }

    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - 0.01, expected + 0.01);

    // ---- Reading ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_gzip_file_on_disk_reads_like_plain_text()
    {
        string path = _dir.File("main.synctex.gz");
        File.WriteAllBytes(path, Gzip(Sample()));

        SyncTexReadResult result = SyncTexReader.ReadFile(path, Options());

        Assert.Null(result.Problem);
        SyncTexDocument document = result.Document!;
        Assert.Equal(2, document.PageCount);
        Assert.False(document.IsTruncated);
        Assert.Equal(Document().RecordCount, document.RecordCount);
    }

    [Fact]
    public void Inputs_are_project_files_only_resolved_against_the_root_with_tex_added_when_the_name_has_no_extension()
    {
        SyncTexDocument document = Document();

        Assert.Equal([ChapterPath, MainPath], document.Inputs.Order(StringComparer.OrdinalIgnoreCase));
        Assert.True(document.HasInput(ChapterPath));
        Assert.False(document.HasInput("/texbundle/article.cls")); // the bundle's class file never counts
        Assert.False(document.HasInput(SharedPath)); // outside the root's folder and not a dependency
    }

    [Fact]
    public void A_file_outside_the_root_counts_when_it_is_one_of_the_compiles_dependencies()
    {
        SyncTexDocument document = Document(options: Options(SharedPath));

        Assert.True(document.HasInput(SharedPath));
        Assert.Equal(new SyncTexInverseResult(SharedPath, 9), document.Inverse(1, 80, 121));
    }

    [Fact]
    public void A_relative_main_file_name_resolves_against_the_root()
    {
        SyncTexDocument document = Document(Sample(mainName: "./main.tex"));

        Assert.True(document.HasInput(MainPath));
        Assert.Equal(1, document.Forward(MainPath, 5)!.Page);
    }

    [Fact]
    public void Text_that_is_not_synctex_is_refused()
    {
        SyncTexReadResult result = ReadText("%PDF-1.7\nnot synctex\n", Options());

        Assert.Null(result.Document);
        Assert.Equal("The file is not SyncTeX data.", result.Problem);
    }

    [Fact]
    public void A_damaged_gzip_stream_is_a_problem_not_an_exception()
    {
        byte[] gzip = Gzip(Sample());
        byte[] broken = [.. gzip.Take(20), .. Enumerable.Repeat((byte)0x55, 200)];

        SyncTexReadResult result = SyncTexReader.Read(new MemoryStream(broken), Options());

        Assert.Null(result.Document);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void A_missing_file_is_a_problem_not_an_exception()
    {
        SyncTexReadResult result = SyncTexReader.ReadFile(_dir.File("nope.synctex.gz"), Options());

        Assert.Null(result.Document);
        Assert.StartsWith("The SyncTeX file could not be read", result.Problem);
    }

    [Fact]
    public void Malformed_records_and_overlong_lines_are_skipped_and_the_rest_still_maps()
    {
        string text = Sample().Replace("{2\n", "{2\n(garbage\nk1,x:1,2\n(1,21:abc,5000000:1,1,1\n" + new string('(', 50_000) + "\n$\n", StringComparison.Ordinal);

        SyncTexDocument document = Document(text, Options() with { MaxLineLength = 1024 });

        Assert.Equal(2, document.Forward(MainPath, 20)!.Page);
        Assert.Equal(6, document.Inverse(1, 150, 74)!.Line);
    }

    [Fact]
    public void A_truncated_file_keeps_what_was_read()
    {
        string text = Sample(postamble: false);
        text = text[..text.IndexOf("}2", StringComparison.Ordinal)]; // TeX stopped mid-page

        SyncTexDocument document = Document(text);

        Assert.True(document.IsTruncated);
        Assert.Equal(2, document.Forward(MainPath, 20)!.Page);
    }

    [Fact]
    public void More_than_the_byte_limit_is_refused()
    {
        SyncTexReadResult result = ReadText(Sample() + new string('%', 200_000), Options() with { MaxBytes = 100_000 });

        Assert.Null(result.Document);
        Assert.Contains("larger than", result.Problem);
    }

    [Fact]
    public void More_than_the_record_limit_is_refused()
    {
        SyncTexReadResult result = ReadText(Sample(), Options() with { MaxRecords = 3 });

        Assert.Null(result.Document);
        Assert.Equal("The SyncTeX file is too large to use.", result.Problem);
    }

    [Fact]
    public void Unit_magnification_and_offsets_of_the_preamble_scale_the_boxes()
    {
        string text = Sample().Replace("Magnification:1000\nUnit:1\nX Offset:0\nY Offset:0\n", "Magnification:2000\nUnit:2\nX Offset:65782\nY Offset:0\n", StringComparison.Ordinal);

        SyncTexRect box = Document(text).Forward(MainPath, 20)!.Boxes[0];

        // unit = 2/65781.76 × 2 bp per recorded unit; x offset = 65782 × 2/65781.76 bp (about 2 bp).
        Near((4736286 * 4 / Bp) + (65782 * 2 / Bp), box.Left);
        Near(20000000 * 4 / Bp, box.Width);
    }

    [Fact]
    public void A_post_scriptum_magnification_and_offset_override_the_preamble()
    {
        SyncTexDocument document = Document(Sample(postScriptum: "Post scriptum:\nMagnification:0.5\nX Offset:1in\nY Offset:0sp\n"));

        SyncTexRect box = document.Forward(MainPath, 20)!.Boxes[0];

        Near((4736286 * 0.5 / Bp) + 72.27 * 65536 / Bp, box.Left); // 1in = 72 bp
        Near(20000000 * 0.5 / Bp, box.Width);
    }

    // ---- Forward search -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_line_inside_a_paragraph_maps_to_the_line_box_that_holds_its_glue()
    {
        SyncTexForwardResult result = Document().Forward(MainPath, 5)!;

        Assert.Equal(1, result.Page);
        SyncTexRect box = Assert.Single(result.Boxes);
        Near(72, box.Left);
        Near((5000000 - 700000) / Bp, box.Top);
        Near(20000000 / Bp, box.Width);
        Near(900000 / Bp, box.Height);
    }

    [Fact]
    public void A_line_with_only_a_box_maps_to_that_box()
    {
        SyncTexForwardResult result = Document().Forward(MainPath, 12)!;

        Assert.Equal(1, result.Page);
        Near(72, Assert.Single(result.Boxes).Left);
    }

    [Fact]
    public void A_line_that_set_nothing_maps_to_the_nearest_line_below_then_above()
    {
        SyncTexDocument document = Document();

        Assert.Equal(document.Forward(MainPath, 7)!.Boxes, document.Forward(MainPath, 8)!.Boxes); // 9 has nothing, 7 does
        Assert.Equal(2, document.Forward(MainPath, 19)!.Page); // 20 is nearer than 12
        Assert.Null(document.Forward(MainPath, 500)); // beyond the search window
    }

    [Fact]
    public void An_included_file_maps_to_its_own_box_and_the_second_page_is_found()
    {
        SyncTexDocument document = Document();

        SyncTexForwardResult chapter = document.Forward(ChapterPath, 2)!;
        Assert.Equal(1, chapter.Page);
        Near((6000000 - 700000) / Bp, Assert.Single(chapter.Boxes).Top);

        Assert.Equal(2, document.Forward(MainPath, 20)!.Page);
    }

    [Fact]
    public void A_file_that_is_not_part_of_the_document_maps_nowhere()
    {
        SyncTexDocument document = Document();

        Assert.Null(document.Forward(_dir.File("other.tex"), 1));
        Assert.Null(document.Forward(MainPath, 0));
    }

    // ---- Inverse search -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_point_in_a_line_box_maps_to_the_record_just_left_of_it()
    {
        SyncTexDocument document = Document();
        double baseline = 5000000 / Bp; // 76 bp

        Assert.Equal(new SyncTexInverseResult(MainPath, 5), document.Inverse(1, 100, baseline - 2)); // after the glue at 72 bp
        Assert.Equal(new SyncTexInverseResult(MainPath, 6), document.Inverse(1, 150, baseline - 2)); // after the kern at 136.8 bp
        Assert.Equal(new SyncTexInverseResult(MainPath, 7), document.Inverse(1, 250, baseline)); // after the math at 182.4 bp
    }

    [Fact]
    public void A_point_in_an_included_files_line_maps_to_that_file()
    {
        Assert.Equal(new SyncTexInverseResult(ChapterPath, 2), Document().Inverse(1, 100, (6000000 / Bp) - 1));
    }

    [Fact]
    public void A_point_between_lines_maps_to_the_nearest_project_line_and_never_to_the_class_file()
    {
        SyncTexDocument document = Document();

        // Below everything on page 1, by the class file's void box at 106 bp: the nearest project line is the chapter's.
        Assert.Equal(new SyncTexInverseResult(ChapterPath, 2), document.Inverse(1, 75, 106));
        Assert.Equal(new SyncTexInverseResult(MainPath, 20), document.Inverse(2, 500, 700));
    }

    [Fact]
    public void A_page_without_data_or_a_non_finite_point_maps_nowhere()
    {
        SyncTexDocument document = Document();

        Assert.Null(document.Inverse(3, 100, 100));
        Assert.Null(document.Inverse(1, double.NaN, 100));
    }

    // ---- The channel message ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Reveal_message_carries_the_boxes_clamped_and_drops_non_finite_ones()
    {
        string json = PdfViewChannel.Reveal(3, 2, [new SyncTexRect(72, 70.5, 304.03, 13.68), new SyncTexRect(double.NaN, 1, 1, 1), new SyncTexRect(-5, 20_000, 10, 10)]);

        Assert.Equal("{\"v\":1,\"type\":\"reveal\",\"revision\":3,\"page\":2,\"boxes\":[{\"x\":72,\"y\":70.5,\"w\":304.03,\"h\":13.68},{\"x\":0,\"y\":14400,\"w\":10,\"h\":0}]}", json);
    }

    [Fact]
    public void Reveal_message_keeps_at_most_the_box_limit()
    {
        SyncTexRect[] many = [.. Enumerable.Range(0, 100).Select(i => new SyncTexRect(i, i, 1, 1))];

        string json = PdfViewChannel.Reveal(1, 1, many);

        Assert.Equal(PdfViewChannel.MaxRevealBoxes, json.Split("\"x\":").Length - 1);
    }
}
