using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>Root detection and dependency discovery over the LaTeX fixtures (SPEC 5.5, ADR 0202).</summary>
public class LatexSourcesTests
{
    [Fact]
    public void A_file_with_documentclass_is_its_own_root()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);

        LatexRoot root = LatexSources.ResolveRoot(Path.Combine(latex, "simple.tex"));

        Assert.Equal(Path.Combine(latex, "simple.tex"), root.RootPath);
        Assert.Equal(LatexRootSource.DocumentClass, root.Source);
        Assert.Null(root.Problem);
    }

    [Fact]
    public void Magic_comment_resolves_to_the_named_root()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");

        LatexRoot root = LatexSources.ResolveRoot(Path.Combine(project, "chapters", "results.tex"));

        Assert.Equal(Path.Combine(project, "main.tex"), root.RootPath);
        Assert.Equal(LatexRootSource.MagicComment, root.Source);
    }

    [Fact]
    public void Without_a_magic_comment_the_including_document_in_a_parent_folder_is_the_root()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");

        LatexRoot root = LatexSources.ResolveRoot(Path.Combine(project, "chapters", "intro.tex"));

        Assert.Equal(Path.Combine(project, "main.tex"), root.RootPath);
        Assert.Equal(LatexRootSource.IncludingDocument, root.Source);
    }

    [Fact]
    public void Magic_comment_to_a_missing_file_falls_back_with_a_problem()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("part.tex"), "% !TEX root = nowhere.tex\n\\section{x}\n");

        LatexRoot root = LatexSources.ResolveRoot(temp.File("part.tex"));

        Assert.Equal(temp.File("part.tex"), root.RootPath);
        Assert.Equal(LatexRootSource.Fallback, root.Source);
        Assert.Contains("nowhere.tex", root.Problem);
    }

    [Fact]
    public void Magic_comment_without_extension_and_with_spaces_is_accepted()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.File("sub"));
        File.WriteAllText(temp.File("my main.tex"), "\\documentclass{article}\n");
        File.WriteAllText(Path.Combine(temp.Path, "sub", "part.tex"), "%  !TeX root =  ../my main  \n");

        LatexRoot root = LatexSources.ResolveRoot(Path.Combine(temp.Path, "sub", "part.tex"));

        Assert.Equal(temp.File("my main.tex"), root.RootPath);
    }

    [Fact]
    public void Commented_out_documentclass_does_not_count()
    {
        Assert.False(LatexSources.HasDocumentClass("% \\documentclass{article}\n\\section{x}"));
        Assert.True(LatexSources.HasDocumentClass("\\% literal percent \\documentclass{article}"));
        Assert.True(LatexSources.HasDocumentClass("  \\documentclass[11pt]{article} % trailing"));
    }

    [Fact]
    public void A_magic_comment_after_the_head_of_the_file_is_ignored()
    {
        string text = string.Concat(Enumerable.Repeat("x\n", LatexSources.MagicCommentLineLimit)) + "% !TEX root = main.tex\n";

        Assert.Null(LatexSources.FindMagicRoot(text));
    }

    [Fact]
    public void Dependencies_of_the_project_include_input_include_and_bib_files()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");

        IReadOnlyList<string> deps = LatexSources.FindDependencies(Path.Combine(project, "main.tex"));

        Assert.Equal(
            new[] { "main.tex", Path.Combine("chapters", "intro.tex"), Path.Combine("chapters", "results.tex"), "refs.bib" }.Order(),
            deps.Select(d => Path.GetRelativePath(project, d)).Order());
    }

    [Fact]
    public void Dependencies_skip_comments_missing_files_and_macro_arguments_and_survive_cycles()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"), "\\documentclass{article}\n% \\input{commented}\n\\input{a}\\input{missing}\\input{#1}\n\\addbibresource{lib.bib}\n");
        File.WriteAllText(temp.File("a.tex"), "\\input{main}\n");
        File.WriteAllText(temp.File("commented.tex"), "x");
        File.WriteAllText(temp.File("lib.bib"), "@book{x,}");

        IReadOnlyList<string> deps = LatexSources.FindDependencies(temp.File("main.tex"));

        Assert.Equal(new[] { "a.tex", "lib.bib", "main.tex" }, deps.Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Missing_inputs_are_listed_apart_from_the_dependencies()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"),
            "\\documentclass{article}\n\\input{a}\\include{chapters/later}\\input{table.txt}\\input{new.tex}\\input{#1}\n% \\input{commented}\n\\bibliography{refs,lib}\n");
        File.WriteAllText(temp.File("a.tex"), "\\input{chapters/later}\\input{deep}\n"); // relative to the root's folder; named twice
        File.WriteAllText(temp.File("lib.bib"), "@book{x,}");

        LatexInputs inputs = LatexSources.FindInputs(temp.File("main.tex"));

        Assert.Equal(LatexSources.FindDependencies(temp.File("main.tex")), inputs.Found);
        Assert.Equal(
            new[] { Path.Combine("chapters", "later.tex"), "deep.tex", "new.tex", "refs.bib", "table.txt", "table.txt.tex" },
            inputs.Missing.Select(p => Path.GetRelativePath(temp.Path, p)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Missing_inputs_are_limited_and_must_be_possible_file_names()
    {
        using var temp = new TempDirectory();
        string names = string.Concat(Enumerable.Range(0, 500).Select(i => $"\\input{{part{i}}}\n"));
        File.WriteAllText(temp.File("many.tex"), names);
        File.WriteAllText(temp.File("odd.tex"), "\\input{a\0b}\\input{folder/}\\input{ok}\n" + (OperatingSystem.IsWindows() ? "\\input{a*b}\\input{x:y:z}\\input{a|b.txt}\n" : string.Empty));

        Assert.Equal(LatexSources.MaxMissingInputs, LatexSources.FindInputs(temp.File("many.tex")).Missing.Count);
        Assert.Equal([temp.File("ok.tex")], LatexSources.FindInputs(temp.File("odd.tex")).Missing);
    }

    [Fact]
    public void Makefile_rules_from_tectonic_are_mapped_back_from_the_output_folder()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        string outDir = Path.Combine(temp.Path, "build", "staging");
        string o = outDir.Replace('\\', '/');
        char s = Path.DirectorySeparatorChar;
        string root = Path.Combine(project, "main.tex").Replace('\\', '/');
        // The shape Tectonic 0.17.0 writes (captured from a real run): inputs other than the root carry the output folder.
        string rules = $"{o}\\main.pdf {o}\\main.log : {root} \\\n  {outDir}{s}refs.bib \\\n  {outDir}{s}chapters/results.tex \\\n  {outDir}{s}chapters/intro.tex\n";

        IReadOnlyList<string> deps = LatexSources.ParseMakefileDependencies(rules, Path.Combine(project, "main.tex"), outDir);

        Assert.Equal(
            new[] { "main.tex", "refs.bib", Path.Combine("chapters", "results.tex"), Path.Combine("chapters", "intro.tex") },
            deps.Select(d => Path.GetRelativePath(project, d)));
    }
}
