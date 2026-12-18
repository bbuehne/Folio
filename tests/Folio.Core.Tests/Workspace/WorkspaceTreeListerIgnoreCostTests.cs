using System.Diagnostics;
using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>
/// folio-24w: what <see cref="WorkspaceTreeLister.IsShown"/> costs for a file under a folder the tree has not listed (the
/// activity feed asks it on the UI thread, ADR 0835). Rules load only when ignored entries are left out of the tree; the load is
/// one small read per folder on the way down, cached per folder until <see cref="WorkspaceTreeLister.InvalidateIgnoreRules"/>.
/// </summary>
public sealed class WorkspaceTreeListerIgnoreCostTests(Xunit.ITestOutputHelper output)
{
    private static readonly WorkspaceTreeOptions HideIgnored = new() { ShowIgnored = false };

    private static string DeepFile(string root, int depth, int rulesPerFile, int branch = 0)
    {
        string folder = root;
        string rules = string.Join('\n', Enumerable.Range(0, rulesPerFile).Select(i => $"build-output-{i}/\n*.tmp{i}\n!keep{i}.tmp{i}"));
        for (int d = 0; d < depth; d++)
        {
            folder = Path.Combine(folder, d == depth - 1 ? $"leaf{branch}" : $"level{d}");
            Directory.CreateDirectory(folder);
            string gitignore = Path.Combine(folder, ".gitignore");
            if (!File.Exists(gitignore))
            {
                File.WriteAllText(gitignore, rules);
            }
        }

        string file = Path.Combine(folder, "notes.md");
        File.WriteAllText(file, "x");
        return file;
    }

    [Theory]
    [InlineData(4, 150)]
    [InlineData(12, 150)]
    [InlineData(30, 150)]
    [InlineData(12, 3)]
    [InlineData(30, 3)]
    public void FirstChangeUnderAnUnlistedDeepFolder_Measured_ReadsOneIgnoreFilePerFolder_ThenNoMore(int depth, int rulesPerFile)
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, ".gitignore"), "node_modules/\n*.log\n");
        string file = DeepFile(temp.Path, depth, rulesPerFile); // 3 rules per entry: 150 = 450 lines per file, 3 = 9 lines
        var fs = new CountingFileSystem();
        var lister = new WorkspaceTreeLister(temp.Path, fs);
        lister.IsShown(file, isDirectory: false, HideIgnored); // JIT warm-up on a throwaway lister's worth of code paths
        lister.InvalidateIgnoreRules();
        int warmReads = fs.Read.Count;

        long start = Stopwatch.GetTimestamp();
        bool first = lister.IsShown(file, isDirectory: false, HideIgnored);
        TimeSpan cold = Stopwatch.GetElapsedTime(start);
        int coldReads = fs.Read.Count - warmReads;

        start = Stopwatch.GetTimestamp();
        bool second = lister.IsShown(file, isDirectory: false, HideIgnored);
        TimeSpan warm = Stopwatch.GetElapsedTime(start);

        output.WriteLine($"depth {depth}, {rulesPerFile * 3} lines per file: first change {cold.TotalMilliseconds:F2} ms ({coldReads} ignore files read), repeat {warm.TotalMilliseconds:F3} ms");
        Assert.True(first);
        Assert.True(second);
        Assert.Equal(coldReads + warmReads, fs.Read.Count); // the repeat read nothing
        Assert.True(coldReads <= depth + 1, $"{coldReads} reads for depth {depth}"); // root + each folder, never more
    }

    [Fact]
    public void RulesAreCachedPerFolder_ASiblingReadsOnlyItsOwnIgnoreFile_AndInvalidationReadsAgain()
    {
        using var temp = new TempDirectory();
        string a = DeepFile(temp.Path, depth: 5, rulesPerFile: 3, branch: 1);
        string b = DeepFile(temp.Path, depth: 5, rulesPerFile: 3, branch: 2);
        var fs = new CountingFileSystem();
        var lister = new WorkspaceTreeLister(temp.Path, fs);

        lister.IsShown(a, isDirectory: false, HideIgnored);
        int afterFirst = fs.Read.Count;
        lister.IsShown(a, isDirectory: false, HideIgnored);
        lister.IsShown(Path.Combine(Path.GetDirectoryName(a)!, "other.md"), isDirectory: false, HideIgnored);
        Assert.Equal(afterFirst, fs.Read.Count); // same folder: cached

        lister.IsShown(b, isDirectory: false, HideIgnored);
        Assert.True(fs.Read.Count - afterFirst <= 1, "the sibling leaf reads at most its own .gitignore"); // shared ancestors cached

        lister.InvalidateIgnoreRules();
        int beforeAgain = fs.Read.Count;
        lister.IsShown(a, isDirectory: false, HideIgnored);
        Assert.True(fs.Read.Count > beforeAgain, "after invalidation the rules are read again");
    }

    [Fact]
    public void NothingIsRead_WhileTheTreeShowsIgnoredEntries()
    {
        using var temp = new TempDirectory();
        string file = DeepFile(temp.Path, depth: 8, rulesPerFile: 3);
        var fs = new CountingFileSystem();
        var lister = new WorkspaceTreeLister(temp.Path, fs);

        Assert.True(lister.IsShown(file, isDirectory: false)); // ShowIgnored defaults to true

        Assert.Empty(fs.Read);
    }
}
