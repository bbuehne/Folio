using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>The log parser over real Tectonic 0.17.0 output captured from the fixtures and test sources (folio-7kw.3).</summary>
public class TectonicLogParserTests
{
    [Fact]
    public void Error_fixture_reports_undefined_control_sequence_at_line_10_of_error_tex()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopyFixtures(temp);
        (string[] console, string? log) = LatexTestData.Capture("error", "error.log");

        IReadOnlyList<LatexDiagnostic> diagnostics = TectonicLogParser.Parse(console, log, root);

        LatexDiagnostic error = Assert.Single(diagnostics);
        Assert.Equal(LatexDiagnosticSeverity.Error, error.Severity);
        Assert.Equal(LatexDiagnosticKind.Error, error.Kind);
        Assert.Equal("error.tex", error.File);
        Assert.Equal(Path.Combine(root, "error.tex"), error.FullPath);
        Assert.Equal(10, error.Line);
        Assert.Equal("Undefined control sequence.", error.Message);
        Assert.Contains(@"\thisCommandDoesNotExist", error.Detail);
    }

    [Fact]
    public void Clean_fixture_has_no_diagnostics()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopyFixtures(temp);
        (string[] console, string? log) = LatexTestData.Capture("simple", "simple.log");

        Assert.Empty(TectonicLogParser.Parse(console, log, root));
    }

    [Fact]
    public void Multi_file_project_tracks_included_files_and_ignores_tectonic_boilerplate()
    {
        using var temp = new TempDirectory();
        string root = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        (string[] console, string? log) = LatexTestData.Capture("project", "main.log");

        IReadOnlyList<LatexDiagnostic> diagnostics = TectonicLogParser.Parse(console, log, root);

        // The only warning in the real log is inputenc's (raised inside inputenc.sty, a bundle file: no path on disk). BibTeX's
        // "errors were issued" console line is Tectonic boilerplate about the included chapter's empty .aux, not a problem.
        LatexDiagnostic warning = Assert.Single(diagnostics);
        Assert.Equal(LatexDiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal("inputenc.sty", warning.File);
        Assert.Null(warning.FullPath);
        Assert.StartsWith("Package inputenc: inputenc package ignored", warning.Message);
    }

    [Fact]
    public void Error_in_a_nested_input_file_is_reported_in_that_file()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopySource(temp, "nested-error");
        (string[] console, string? log) = LatexTestData.Capture("nested-error", "main.log");

        IReadOnlyList<LatexDiagnostic> diagnostics = TectonicLogParser.Parse(console, log, root);

        LatexDiagnostic error = Assert.Single(diagnostics);
        Assert.Equal("parts/second", error.File);
        Assert.Equal(Path.Combine(root, "parts", "second.tex"), error.FullPath);
        Assert.Equal(3, error.Line);
        Assert.Contains(@"\undefinedmacroinsecond", error.Detail);
    }

    [Fact]
    public void LaTeX_environment_error_has_its_line()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopySource(temp, "env-error");
        (string[] console, string? log) = LatexTestData.Capture("env-error", "env-error.log");

        LatexDiagnostic error = Assert.Single(TectonicLogParser.Parse(console, log, root));

        Assert.Equal(5, error.Line);
        Assert.Equal(Path.Combine(root, "env-error.tex"), error.FullPath);
        Assert.Equal(@"LaTeX Error: \begin{itemize} on input line 3 ended by \end{enumerate}.", error.Message);
    }

    [Fact]
    public void Missing_package_is_a_missing_file_error()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopySource(temp, "missing-package");
        (string[] console, string? log) = LatexTestData.Capture("missing-package", "missing-package.log");

        LatexDiagnostic error = Assert.Single(TectonicLogParser.Parse(console, log, root));

        Assert.Equal(LatexDiagnosticKind.MissingFile, error.Kind);
        Assert.Equal(LatexDiagnosticSeverity.Error, error.Severity);
        Assert.Equal("LaTeX Error: File `foliononexistentpackage.sty' not found.", error.Message);
        Assert.Equal(Path.Combine(root, "missing-package.tex"), error.FullPath);
        Assert.Equal(3, error.Line); // TeX notices at \begin{document}, the line after the \usepackage
    }

    [Fact]
    public void Warnings_cover_references_citations_and_bad_boxes_once_each()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopySource(temp, "warnings");
        (string[] console, string? log) = LatexTestData.Capture("warnings", "warnings.log");

        IReadOnlyList<LatexDiagnostic> diagnostics = TectonicLogParser.Parse(console, log, root);

        Assert.All(diagnostics, d => Assert.Equal(LatexDiagnosticSeverity.Warning, d.Severity));
        Assert.All(diagnostics, d => Assert.Equal(Path.Combine(root, "warnings.tex"), d.FullPath));
        Assert.Collection(
            diagnostics,
            d => { Assert.Equal(LatexDiagnosticKind.UndefinedReference, d.Kind); Assert.Equal(4, d.Line); Assert.Contains("sec:nowhere", d.Message); },
            d => { Assert.Equal(LatexDiagnosticKind.UndefinedCitation, d.Kind); Assert.Equal(4, d.Line); Assert.Contains("nobody2026", d.Message); },
            d => { Assert.Equal(LatexDiagnosticKind.BadBox, d.Kind); Assert.Equal(6, d.Line); Assert.StartsWith("Overfull", d.Message); },
            d => { Assert.Equal(LatexDiagnosticKind.BadBox, d.Kind); Assert.Equal(8, d.Line); Assert.StartsWith("Underfull", d.Message); });
    }

    [Fact]
    public void Console_alone_still_gives_located_errors_when_TeX_wrote_no_log()
    {
        using var temp = new TempDirectory();
        string root = LatexTestData.CopyFixtures(temp);
        (string[] console, _) = LatexTestData.Capture("error", null);

        LatexDiagnostic error = Assert.Single(TectonicLogParser.Parse(console, null, root));

        Assert.Equal(10, error.Line);
        Assert.Equal(Path.Combine(root, "error.tex"), error.FullPath);
    }

    [Fact]
    public void Unlocated_tectonic_errors_keep_their_cause()
    {
        string[] console =
        [
            "error: failed to open bundle https://relay.fullyjustified.net/default_bundle_v33.tar",
            "caused by: error sending request for url",
            "error: the XeTeX engine had an unrecoverable error",
        ];

        LatexDiagnostic error = Assert.Single(TectonicLogParser.Parse(console, null, Path.GetTempPath()));

        Assert.Null(error.File);
        Assert.Null(error.Line);
        Assert.Equal("failed to open bundle https://relay.fullyjustified.net/default_bundle_v33.tar (error sending request for url)", error.Message);
    }

    [Fact]
    public void File_line_error_style_lines_are_parsed()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("doc.tex"), "x");
        string log = "(doc.tex\n./doc.tex:12: Undefined control sequence.\nl.12 \\foo\n)\n";

        LatexDiagnostic error = Assert.Single(TectonicLogParser.Parse([], log, temp.Path));

        Assert.Equal(12, error.Line);
        Assert.Equal(temp.File("doc.tex"), error.FullPath);
    }

    [Fact]
    public void Wrapped_log_lines_are_joined_before_parsing()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("doc.tex"), "x");
        // TeX breaks log lines at 79 characters; the warning's line number lands on the next line.
        const string Prefix = "LaTeX Warning: Reference `";
        const string Suffix = "' on page 1";
        string first = Prefix + new string('x', 79 - Prefix.Length - Suffix.Length) + Suffix;
        Assert.Equal(79, first.Length);
        string log = $"(doc.tex\n{first}\n undefined on input line 42.\n\n)\n";

        LatexDiagnostic warning = Assert.Single(TectonicLogParser.Parse([], log, temp.Path));

        Assert.Equal(LatexDiagnosticKind.UndefinedReference, warning.Kind);
        Assert.Equal(42, warning.Line);
    }

    [Fact]
    public void A_line_number_too_large_to_be_one_is_left_out_and_the_problem_is_still_reported()
    {
        const string huge = "99999999999999999999";
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "main.tex"), "x");
        string log = string.Join('\n',
            "(./main.tex",
            "! Undefined control sequence.",
            $"l.{huge} \\nope",
            "",
            $"main.tex:{huge}: Missing $ inserted",
            $"LaTeX Warning: Reference `a' on page 1 undefined on input line {huge}.",
            "",
            $@"Overfull \hbox (1.0pt too wide) in paragraph at lines {huge}--{huge}",
            " []",
            ")");

        IReadOnlyList<LatexDiagnostic> fromLog = TectonicLogParser.Parse(null, log, temp.Path);
        Assert.Equal(
            [LatexDiagnosticKind.Error, LatexDiagnosticKind.Error, LatexDiagnosticKind.UndefinedReference, LatexDiagnosticKind.BadBox],
            fromLog.Select(d => d.Kind));
        Assert.All(fromLog, d => Assert.Null(d.Line));

        LatexDiagnostic fromConsole = Assert.Single(TectonicLogParser.Parse([$"error: main.tex:{huge}: Something"], null, temp.Path));
        Assert.Equal((null, "main.tex"), (fromConsole.Line, fromConsole.File));
    }
}
