using Folio.Core.Links;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Workspace;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Links;

/// <summary>
/// The workspace link index (folio-d64.10, ADR 0845): problems and backlinks across a real temp folder, the preview's slug and link rules,
/// ignored schemes, skipped and ignored folders, the caps, and incremental updates from fake workspace-watch events.
/// </summary>
public sealed class LinkIndexTests
{
    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Write(string root, string relative, string content)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static async Task<LinkIndex> BuiltAsync(string root, CountingFileSystem? fs = null, LinkIndexLimits? limits = null)
    {
        var index = new LinkIndex(root, fs, limits: limits, refreshDelay: Quick, maxRefreshWait: TimeSpan.FromMilliseconds(200));
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.True(index.IsComplete);
        return index;
    }

    private static List<(string File, int Line, LinkProblemKind Kind, string Target)> Rows(LinkIndex index) =>
        [.. index.Snapshot.Problems.Select(p => (p.SourceRelativePath, p.Line, p.Kind, p.Target))];

    private static FolderEntryChange Change(string root, string path, FolderEntryChangeKind kind, bool isDirectory = false, string? oldPath = null) =>
        new(DateTimeOffset.UtcNow, PathPolicy.Normalize(root), path, kind, isDirectory, oldPath);

    private static async Task SettleAsync(LinkIndex index)
    {
        await Task.Delay(Quick * 3, Ct); // past the quiet period, so the change has been taken
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task Broken_files_images_and_anchors_are_reported_and_good_links_are_not()
    {
        using var temp = new TempDirectory();
        string root = temp.Path;
        Write(root, "guide.md", "# Setup\n\n## Café Über\n\n## Intro\n\n## Intro\n\n<a id=\"custom\"></a>\n");
        Write(root, "my file.md", "# Spaced\n");
        Write(root, "img/logo.png", "png");
        Write(root, "docs/page.html", "<html><body><h2 id=\"part\">Part</h2><a href=\"../guide.md#setup\">g</a><a href=\"#nope\">n</a></body></html>");
        Write(root, "index.md", string.Join('\n',
            "# Index",
            "[ok](guide.md) [ok anchor](guide.md#setup) [prefixed](guide.md#user-content-setup) [upper](guide.md#Setup)",
            "[unicode](guide.md#café-über) [encoded](guide.md#caf%C3%A9-%C3%BCber) [dup](guide.md#intro-1) [html id](guide.md#custom)",
            "[spaced](my%20file.md) [angle](<my file.md>) [up](docs/../guide.md) [html part](docs/page.html#part)",
            "[missing](nothere.md) [bad anchor](guide.md#intro-2) [bad html anchor](docs/page.html#gone)",
            "![logo](img/logo.png) ![gone](img/gone.png) [self](#index) [self bad](#nowhere)",
            "[web](https://example.com/x.md) [mail](mailto:a@b.c) [ftp](ftp://x/y.md) [data](data:text/plain,x)",
            ""));

        using LinkIndex index = await BuiltAsync(root);

        Assert.Equal(
            [
                ("docs/page.html", 1, LinkProblemKind.MissingAnchor, "#nope"),
                ("index.md", 5, LinkProblemKind.MissingFile, "nothere.md"),
                ("index.md", 5, LinkProblemKind.MissingAnchor, "guide.md#intro-2"),
                ("index.md", 5, LinkProblemKind.MissingAnchor, "docs/page.html#gone"),
                ("index.md", 6, LinkProblemKind.MissingImage, "img/gone.png"),
                ("index.md", 6, LinkProblemKind.MissingAnchor, "#nowhere"),
            ],
            Rows(index));
        LinkProblem missing = index.Snapshot.Problems[1];
        Assert.Equal("File not found: nothere.md", missing.Message);
        Assert.Equal(Path.Combine(root, "index.md"), missing.SourcePath);
        Assert.Equal(4, index.Snapshot.DocumentsRead); // index.md, guide.md, my file.md, page.html
    }

    [Fact]
    public async Task Links_the_preview_refuses_are_notes_and_external_anchor_and_code_links_are_not()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "# A\n");
        Write(temp.Path, "index.md", string.Join('\n',
            "[root](/docs/a.md) [back](\\docs\\a.md)",
            "[drive](C:/x.md) [drive back](C:\\x.md) [lower](d:/y.md)",
            "[unc](\\\\\\\\server\\\\share\\\\a.md) [slashes](//server/share) ![img](/img/p.png)",
            "[web](https://example.com/x.md) [mail](mailto:a@b.c) [anchor](#index) [ok](a.md) [no](missing.md)",
            "`[code](/in/code.md)`",
            "",
            "```",
            "[fenced](C:/fenced.md)",
            "```",
            "# Index",
            ""));
        Write(temp.Path, "page.html", "<a href=\"/site/a.html\">x</a> <a href=\"C:\\x.html\">y</a> <a href=\"https://example.com/\">z</a>");

        using LinkIndex index = await BuiltAsync(temp.Path);

        Assert.Equal(
            [
                ("index.md", 1, LinkProblemKind.RootAbsoluteLink, "/docs/a.md"),
                ("index.md", 1, LinkProblemKind.RootAbsoluteLink, "\\docs\\a.md"),
                ("index.md", 2, LinkProblemKind.DrivePathLink, "C:/x.md"),
                ("index.md", 2, LinkProblemKind.DrivePathLink, "C:\\x.md"),
                ("index.md", 2, LinkProblemKind.DrivePathLink, "d:/y.md"),
                ("index.md", 3, LinkProblemKind.NetworkLink, "\\\\server\\share\\a.md"),
                ("index.md", 3, LinkProblemKind.NetworkLink, "//server/share"),
                ("index.md", 3, LinkProblemKind.RootAbsoluteLink, "/img/p.png"),
                ("index.md", 4, LinkProblemKind.MissingFile, "missing.md"),
                ("page.html", 1, LinkProblemKind.RootAbsoluteLink, "/site/a.html"),
                ("page.html", 1, LinkProblemKind.DrivePathLink, "C:\\x.html"),
            ],
            Rows(index));
        LinkProblem[] notes = [.. index.Snapshot.Problems.Where(p => p.IsNote)];
        Assert.Equal(10, notes.Length);
        Assert.Equal("Folio does not open root-absolute links (/docs/a.md). Use a path relative to this file.", notes[0].Message);
        Assert.Equal("Folio does not open links to drive paths (C:/x.md). Use a path relative to this file.", notes[2].Message);
        Assert.Equal("Folio does not open network (UNC) links (//server/share).", notes[6].Message);
        Assert.False(index.Snapshot.Problems.Single(p => p.Kind == LinkProblemKind.MissingFile).IsNote);
    }

    [Fact]
    public async Task Letter_case_differences_are_a_note_not_an_error()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "Docs/README.md", "# Read me\n");
        Write(temp.Path, "a.md", "[x](docs/readme.md) [y](Docs/README.md)\n");
        using LinkIndex index = await BuiltAsync(temp.Path);

        LinkProblem note = Assert.Single(index.Snapshot.Problems);
        Assert.Equal(LinkProblemKind.CaseMismatch, note.Kind);
        Assert.True(note.IsNote);
        Assert.Equal("docs/readme.md", note.Target);
        Assert.Equal("Letter case differs from the file on disk (Docs/README.md): the link works on Windows and on most Macs, but would break on a case-sensitive file system.", note.Message);
        Assert.Equal(2, index.Snapshot.BacklinksTo(Path.Combine(temp.Path, "Docs", "README.md")).Count); // both still link to it
    }

    [Fact]
    public async Task Backlinks_list_the_linking_files_with_line_and_context()
    {
        using var temp = new TempDirectory();
        string guide = Write(temp.Path, "docs/guide.md", "# Guide\n[self](#guide) [also self](guide.md)\n");
        Write(temp.Path, "index.md", "intro\n\nRead [the guide](docs/guide.md#guide).\n");
        Write(temp.Path, "notes/n.md", "[up](../docs/guide.md)\n");
        Write(temp.Path, "site.html", "<a href=\"docs/guide.md\">g</a>");
        using LinkIndex index = await BuiltAsync(temp.Path);

        IReadOnlyList<Backlink> links = index.Snapshot.BacklinksTo(guide.ToUpperInvariant()); // the path match ignores case
        Assert.Equal(
            [("index.md", 3, "guide", "Read [the guide](docs/guide.md#guide)."), ("notes/n.md", 1, (string?)null, "[up](../docs/guide.md)"), ("site.html", 1, null, "<a href=\"docs/guide.md\">g</a>")],
            links.Select(b => (b.SourceRelativePath, b.Line, b.Fragment, b.Context)));
        Assert.Empty(index.Snapshot.BacklinksTo(Path.Combine(temp.Path, "index.md")));
    }

    [Fact]
    public async Task Skipped_and_gitignored_folders_are_not_read_but_their_files_still_count_as_targets()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "build/\n");
        Write(temp.Path, "node_modules/pkg/readme.md", "[broken](nope.md)\n");
        Write(temp.Path, "build/out.md", "[broken](nope.md)\n");
        Write(temp.Path, "a.md", "[pkg](node_modules/pkg/readme.md) [out](build/out.md) [gone](build/gone.md)\n");
        var fs = new CountingFileSystem();
        using LinkIndex index = await BuiltAsync(temp.Path, fs);

        Assert.Equal([("a.md", 1, LinkProblemKind.MissingFile, "build/gone.md")], Rows(index));
        Assert.Empty(fs.Touched("node_modules"));
        Assert.DoesNotContain(fs.Read, p => p.EndsWith("out.md", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, index.Snapshot.DocumentsRead);
    }

    [Fact]
    public async Task The_caps_bound_documents_size_problems_and_files_and_are_reported()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 5; i++)
        {
            Write(temp.Path, $"d{i}.md", $"[a](gone{i}a.md) [b](gone{i}b.md)\n");
        }

        Write(temp.Path, "z-big.md", new string('x', 5000) + "\n[c](gone.md)\n");
        var limits = new LinkIndexLimits { MaxDocuments = 4, MaxDocumentBytes = 1000, MaxProblems = 5 };
        using LinkIndex index = await BuiltAsync(temp.Path, limits: limits);
        LinkIndexSnapshot snapshot = index.Snapshot;
        Assert.Equal(4, snapshot.DocumentsRead);
        Assert.Equal(2, snapshot.DocumentsOverCap); // d4.md and z-big.md come after the first four
        Assert.Equal(5, snapshot.Problems.Count);
        Assert.Equal(3, snapshot.ProblemsNotKept);

        using LinkIndex sized = await BuiltAsync(temp.Path, limits: new LinkIndexLimits { MaxDocumentBytes = 1000 });
        Assert.Equal(1, sized.Snapshot.DocumentsTooLarge);
        Assert.Equal(5, sized.Snapshot.DocumentsRead);

        using LinkIndex files = await BuiltAsync(temp.Path, limits: new LinkIndexLimits { MaxFiles = 3 });
        Assert.True(files.Snapshot.FilesCapped);
        Assert.Equal(3, files.Snapshot.DocumentsRead);
    }

    [Fact]
    public async Task A_content_change_re_reads_only_that_document()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[b](b.md#one)\n");
        Write(temp.Path, "b.md", "# One\n");
        Write(temp.Path, "c.md", "# C\n");
        var fs = new CountingFileSystem();
        using LinkIndex index = await BuiltAsync(temp.Path, fs);
        Assert.Empty(index.Snapshot.Problems);
        Assert.Equal(3, index.LastUpdateDocumentsRead);

        string b = Path.Combine(temp.Path, "b.md");
        File.WriteAllText(b, "# Two\n");
        index.OnFolderChange(Change(temp.Path, b, FolderEntryChangeKind.Changed));
        await SettleAsync(index);

        Assert.Equal(1, index.LastUpdateDocumentsRead);
        Assert.Equal([("a.md", 1, LinkProblemKind.MissingAnchor, "b.md#one")], Rows(index));

        // A change to an image or other non-document file does not cause an update at all.
        int total = index.TotalDocumentsRead;
        index.OnFolderChange(Change(temp.Path, Path.Combine(temp.Path, "pic.png"), FolderEntryChangeKind.Changed));
        Assert.False(index.IsBuilding);
        Assert.Equal(total, index.TotalDocumentsRead);
    }

    [Fact]
    public async Task A_document_that_shrinks_below_the_limit_is_read_again_and_one_that_grows_past_it_is_not()
    {
        using var temp = new TempDirectory();
        string big = Write(temp.Path, "big.md", "[c](gone.md)\n" + new string('x', 5000));
        using LinkIndex index = await BuiltAsync(temp.Path, limits: new LinkIndexLimits { MaxDocumentBytes = 1000 });
        Assert.Equal((1, 0), (index.Snapshot.DocumentsTooLarge, index.Snapshot.DocumentsRead));

        File.WriteAllText(big, "[c](gone.md)\n");
        index.OnFolderChange(Change(temp.Path, big, FolderEntryChangeKind.Changed));
        await SettleAsync(index);
        Assert.Equal((0, 1), (index.Snapshot.DocumentsTooLarge, index.Snapshot.DocumentsRead));
        Assert.Equal([("big.md", 1, LinkProblemKind.MissingFile, "gone.md")], Rows(index));

        File.WriteAllText(big, "[c](gone.md)\n" + new string('x', 5000));
        index.OnFolderChange(Change(temp.Path, big, FolderEntryChangeKind.Changed));
        await SettleAsync(index);
        Assert.Equal((1, 0), (index.Snapshot.DocumentsTooLarge, index.Snapshot.DocumentsRead));
    }

    [Fact]
    public async Task Created_deleted_and_renamed_files_re_list_and_read_only_new_documents()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[n](new.md) [k](keep.md)\n");
        string keep = Write(temp.Path, "keep.md", "# Keep\n");
        using LinkIndex index = await BuiltAsync(temp.Path);
        Assert.Equal([("a.md", 1, LinkProblemKind.MissingFile, "new.md")], Rows(index));

        string created = Write(temp.Path, "new.md", "[a](a.md)\n");
        index.OnFolderChange(Change(temp.Path, created, FolderEntryChangeKind.Created));
        await SettleAsync(index);
        Assert.Empty(Rows(index));
        Assert.Equal(1, index.LastUpdateDocumentsRead); // only new.md: a.md and keep.md are unchanged
        Assert.Single(index.Snapshot.BacklinksTo(Path.Combine(temp.Path, "a.md")));

        string moved = Path.Combine(temp.Path, "kept.md");
        File.Move(keep, moved);
        index.OnFolderChange(Change(temp.Path, moved, FolderEntryChangeKind.Renamed, oldPath: keep));
        await SettleAsync(index);
        Assert.Equal([("a.md", 1, LinkProblemKind.MissingFile, "keep.md")], Rows(index));

        File.Delete(created);
        index.OnFolderChange(Change(temp.Path, created, FolderEntryChangeKind.Deleted));
        await SettleAsync(index);
        Assert.Equal([("a.md", 1, LinkProblemKind.MissingFile, "new.md"), ("a.md", 1, LinkProblemKind.MissingFile, "keep.md")], Rows(index));
        Assert.Empty(index.Snapshot.BacklinksTo(Path.Combine(temp.Path, "a.md")));
    }

    [Fact]
    public async Task An_ignore_file_change_and_folder_events_re_list_and_children_only_events_are_ignored()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[x](drafts/x.md)\n");
        Write(temp.Path, "drafts/x.md", "[broken](nope.md)\n");
        using LinkIndex index = await BuiltAsync(temp.Path);
        Assert.Equal([("drafts/x.md", 1, LinkProblemKind.MissingFile, "nope.md")], Rows(index));

        string ignore = Write(temp.Path, ".gitignore", "drafts/\n");
        index.OnFolderChange(Change(temp.Path, ignore, FolderEntryChangeKind.Created));
        await SettleAsync(index);
        Assert.Empty(Rows(index)); // drafts/ is ignored now: x.md is not read, but it still exists as a link target

        index.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, Path.Combine(temp.Path, "node_modules"), Path.Combine(temp.Path, "node_modules", "y.md"), FolderEntryChangeKind.Created, false, ChildrenOnly: true));
        Assert.False(index.IsBuilding);

        Directory.Delete(Path.Combine(temp.Path, "drafts"), recursive: true);
        index.OnFolderChange(Change(temp.Path, Path.Combine(temp.Path, "drafts"), FolderEntryChangeKind.Deleted, isDirectory: true));
        await SettleAsync(index);
        Assert.Equal([("a.md", 1, LinkProblemKind.MissingFile, "drafts/x.md")], Rows(index));
    }

    [Fact]
    public async Task Start_returns_while_the_build_runs_and_dispose_cancels_it()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[x](x.md)\n");
        using var hold = new ManualResetEventSlim(false);
        var fs = new CountingFileSystem { BeforeRead = _ => hold.Wait(TimeSpan.FromSeconds(10)) };
        var index = new LinkIndex(temp.Path, fs, refreshDelay: Quick);
        index.Start(); // returns at once although the read is held
        Assert.True(index.IsBuilding);
        Assert.False(index.IsComplete);
        index.Dispose();
        hold.Set();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Empty(index.Snapshot.Problems);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_listed_reports_an_error()
    {
        using var temp = new TempDirectory();
        string root = Path.Combine(temp.Path, "gone");
        Directory.CreateDirectory(root);
        var index = new LinkIndex(root, refreshDelay: Quick);
        Directory.Delete(root);
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.NotNull(index.Error);
        Assert.Empty(index.Snapshot.Problems);
        index.Dispose();
    }

    [Theory]
    [InlineData("setup", true)]
    [InlineData("Setup", true)]
    [InlineData("user-content-setup", true)]
    [InlineData("intro-1", true)]
    [InlineData("intro-2", false)]
    [InlineData("custom", true)]
    [InlineData("user-content-custom", true)]
    [InlineData("Custom", false)]
    public void Markdown_anchors_follow_the_preview_rules(string fragment, bool found)
    {
        ScannedLinks scan = MarkdownLinkScanner.Scan("# Setup\n# Intro\n# Intro\n<a id=\"custom\"></a>\n", cancellationToken: Ct);
        Assert.Equal(found, LinkIndex.HasAnchor(scan, markdown: true, fragment));
    }

    [Theory]
    [InlineData("part", true)]
    [InlineData("Part", false)]
    [InlineData("top", true)]
    [InlineData("", true)]
    public void HTML_anchors_are_exact_ids(string fragment, bool found)
    {
        ScannedLinks scan = HtmlLinkScanner.Scan("<p id=\"part\">x</p>", cancellationToken: Ct);
        Assert.Equal(found, LinkIndex.HasAnchor(scan, markdown: false, fragment));
    }

    [Fact]
    public async Task One_document_that_fails_unexpectedly_is_counted_and_the_others_are_checked()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[gone](nothere.md)\n");
        Write(temp.Path, "bad.md", "[gone](nothere.md)\n");
        Write(temp.Path, "c.md", "[gone](nothere.md) [back](bad.md)\n");
        var fs = new CountingFileSystem
        {
            BeforeRead = path =>
            {
                if (path.EndsWith("bad.md", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Unexpected.");
                }
            },
        };
        using LinkIndex index = await BuiltAsync(temp.Path, fs);
        Assert.Null(index.Error);
        Assert.Equal(["a.md", "c.md"], Rows(index).Select(r => r.File));
        Assert.Equal((2, 1), (index.Snapshot.DocumentsRead, index.Snapshot.DocumentsUnreadable));
    }

    [Fact]
    public async Task An_unexpected_failure_ends_the_update_with_an_error_and_the_next_one_recovers()
    {
        using var temp = new TempDirectory();
        string document = Write(temp.Path, "a.md", "[gone](nothere.md)\n");
        var fs = new ListingFileSystem { Broken = true };
        using var index = new LinkIndex(temp.Path, fs, refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(index.IsBuilding);
        Assert.Equal("Unexpected.", index.Error);

        fs.Broken = false;
        index.OnFolderChange(Change(temp.Path, document, FolderEntryChangeKind.Created));
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Null(index.Error);
        Assert.Single(index.Snapshot.Problems);
    }

    [Fact]
    public async Task A_subscriber_that_throws_does_not_leave_the_index_running()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "[gone](nothere.md)\n");
        using var index = new LinkIndex(temp.Path, refreshDelay: Quick);
        index.Changed += (_, _) => throw new InvalidOperationException("Subscriber.");
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(index.IsBuilding);
        Assert.Single(index.Snapshot.Problems);
    }

    /// <summary>The real file system, or one whose listing fails in a way nobody expects.</summary>
    private sealed class ListingFileSystem : Folio.Core.Workspace.IWorkspaceFileSystem
    {
        private static readonly Folio.Core.Workspace.PhysicalWorkspaceFileSystem Real = Folio.Core.Workspace.PhysicalWorkspaceFileSystem.Instance;

        public bool Broken { get; set; }

        public IEnumerable<Folio.Core.Workspace.WorkspaceEntry> EnumerateDirectory(string directoryPath) =>
            Broken ? throw new InvalidOperationException("Unexpected.") : Real.EnumerateDirectory(directoryPath);

        public byte[] ReadFile(string filePath, long maxBytes) => Real.ReadFile(filePath, maxBytes);

        public bool DirectoryExists(string path) => Real.DirectoryExists(path);

        public bool FileExists(string path) => Real.FileExists(path);
    }
}
