using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Latex;

/// <summary>
/// Paths named inside a LaTeX document stay on local drives or on the document's own share (folio-yzu.5, ADR 0202 addendum). The
/// <c>//?/</c> form of a local file stands in for a network place: it exists, so a test sees whether the file system was asked. On a
/// Mac the <c>/.nofollow/</c> form does the same, and <c>/net</c> is where the names of other computers are.
/// </summary>
public sealed class LatexNamedPathTests
{
    private static readonly string Share = OperatingSystem.IsWindows() ? "//server/share" : "/net/server/share";

    private static string Device(string path) => OperatingSystem.IsWindows() ? "//?/" + path.Replace('\\', '/') : "/.nofollow" + path;

    [Theory]
    [InlineData("//server/share/x.tex", @"C:\docs")]
    [InlineData(@"\\server\share\x.tex", @"C:\docs")]
    [InlineData(@"/\server/share/x.tex", @"C:\docs")]
    [InlineData("//server/share/a~1.tex", @"C:\docs")]
    [InlineData("//?/C:/docs/x.tex", @"C:\docs")]
    [InlineData("//?/UNC/server/share/x.tex", @"C:\docs")]
    [InlineData("//./pipe/x", @"C:\docs")]
    [InlineData(@"\??\C:\docs\x.tex", @"C:\docs")]
    [InlineData("N:/x.tex", @"C:\docs")]
    [InlineData("//server/other/x.tex", @"\\server\share\docs")]
    [InlineData("//server2/share/x.tex", @"\\server\share\docs")]
    [InlineData("N:/x.tex", @"\\server\share\docs")]
    [InlineData("//server/share/x.tex", @"N:\docs")]
    public void A_network_or_device_path_is_refused(string name, string folder)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);

        Assert.Null(LatexNamedPath.Resolve(name, folder, out bool refused, root => root.StartsWith('N')));
        Assert.True(refused);
    }

    [Theory]
    [InlineData("x.tex", @"C:\docs", @"C:\docs\x.tex")]
    [InlineData("../x.tex", @"C:\docs\sub", @"C:\docs\x.tex")]
    [InlineData(@"C:\other\x.tex", @"C:\docs", @"C:\other\x.tex")]
    [InlineData("D:/bib/x.bib", @"C:\docs", @"D:\bib\x.bib")]
    [InlineData("/bib/x.bib", @"C:\docs", @"C:\bib\x.bib")]
    [InlineData("x.tex", @"\\server\share\docs", @"\\server\share\docs\x.tex")]
    [InlineData("//Server/Share/x.tex", @"\\server\share\docs", @"\\Server\Share\x.tex")]
    [InlineData("N:/x.tex", @"N:\docs", @"N:\x.tex")]
    [InlineData("C:/x.tex", @"\\server\share\docs", @"C:\x.tex")]
    public void A_local_path_and_the_documents_own_share_are_allowed(string name, string folder, string expected)
    {
        Assert.Equal(Here(expected), LatexNamedPath.Resolve(Here(name), Here(folder), out bool refused, root => root.StartsWith('N')));
        Assert.False(refused);
    }

    [Theory]
    [InlineData("/net/server/x.tex", "/Users/me/docs", null)]
    [InlineData("../../../net/server/x.tex", "/Users/me/docs", null)]
    [InlineData("/dev/fd/0", "/Users/me/docs", null)]
    [InlineData("/net/other/x.tex", "/net/server/docs", null)]
    [InlineData("x.tex", "/Users/me/docs", "/Users/me/docs/x.tex")]
    [InlineData("/Volumes/USB/x.bib", "/Users/me/docs", "/Volumes/USB/x.bib")]
    [InlineData("../x.tex", "/net/server/docs", "/net/server/x.tex")] // where the document is itself
    public void On_a_mac_a_name_stays_out_of_devices_and_other_computers(string name, string folder, string? expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Paths that start with / are absolute on macOS only.");
        Assert.Equal(expected, LatexNamedPath.Resolve(name, folder, out bool refused));
        Assert.Equal(expected is null, refused);
    }

    [Fact]
    public void A_name_that_is_no_path_is_neither() =>
        Assert.True(LatexNamedPath.Resolve("a\0b", Here(@"C:\docs"), out bool refused) is null && !refused);

    [Fact]
    public void A_root_comment_that_names_a_network_place_is_not_followed_and_says_so()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"), "\\documentclass{article}\n");
        File.WriteAllText(temp.File("part.tex"), $"% !TEX root = {Device(temp.File("main.tex"))}\n\\section{{x}}\n");

        LatexRoot root = LatexSources.ResolveRoot(temp.File("part.tex"));

        Assert.Equal(temp.File("part.tex"), root.RootPath);
        Assert.Equal(LatexRootSource.Fallback, root.Source);
        Assert.Contains("network", root.Problem, StringComparison.Ordinal);
        Assert.Contains("% !TEX root", root.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Included_files_on_a_network_place_are_not_dependencies_and_are_listed()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("a.tex"), "a");
        File.WriteAllText(temp.File("b.bib"), "b");
        string a = Device(temp.File("a.tex"));
        string b = Device(temp.File("b.bib"));
        File.WriteAllText(temp.File("part.tex"), $"\\includegraphics[width=1cm]{{{Share}/p.png}}\n");
        File.WriteAllText(temp.File("main.tex"),
            $"\\documentclass{{article}}\n\\input{{{a}}}\n\\addbibresource{{{b}}}\n\\input{{part}}\n\\input {Share}/bare.tex\n% \\input{{{Share}/comment}}\n\\url{{//example.com/x}}\n");

        Assert.Equal([temp.File("main.tex"), temp.File("part.tex")], LatexSources.FindDependencies(temp.File("main.tex")));
        Assert.Equal([a, b, $"{Share}/bare.tex", $"{Share}/p.png"], LatexSources.FindNetworkInputs(temp.File("main.tex")));
    }

    [Fact]
    public void Missing_files_on_a_network_place_are_not_candidates_to_watch()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"),
            $"\\input{{{Share}/new}}\\include{{{Device(temp.File("new.tex"))}}}\\bibliography{{{Share}/refs}}\\input{{here}}\n");

        Assert.Equal([temp.File("here.tex")], LatexSources.FindInputs(temp.File("main.tex")).Missing);
    }

    [Fact]
    public void Makefile_rules_synctex_names_and_log_names_on_a_network_place_are_ignored()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("a.tex"), "a");
        string a = Device(temp.File("a.tex"));

        Assert.Equal([temp.File("a.tex")], LatexSources.ParseMakefileDependencies($"out.pdf: {temp.File("a.tex")} {a}", temp.File("main.tex"), temp.File("out")));
        Assert.Null(SyncTexReader.ResolveInput(a, new SyncTexReadOptions { RootDirectory = temp.Path, ProjectFiles = [Path.GetFullPath(a)] }));
        IReadOnlyList<LatexDiagnostic> log = TectonicLogParser.Parse([$"error: {a}:3: Undefined control sequence"], null, temp.Path);
        Assert.All(log, d => Assert.Null(d.FullPath));
    }

    [Fact]
    public async Task A_document_that_reads_from_a_network_place_is_not_compiled_and_the_message_says_why()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("main.tex"), $"\\documentclass{{article}}\n\\bibliography{{{Share}/refs}}\n");
        var runner = new TectonicCompilerTests.FakeRunner((_, _, _) => Task.FromResult(new ExternalProcessExit(0, false)));
        var compiler = new TectonicCompiler(new TectonicCompilerTests.FakeEngine(), new TectonicLayout(temp.File("cache")), runner);

        LatexCompileResult result = await compiler.CompileAsync(temp.File("main.tex"), null, TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.Failed, result.Status);
        Assert.Contains($"{Share}/refs", result.Message, StringComparison.Ordinal);
        Assert.Contains("network", result.Message, StringComparison.Ordinal);
        Assert.Empty(runner.Starts);
        Assert.Equal([temp.File("main.tex")], result.Dependencies);
    }
}
