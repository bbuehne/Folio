using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0822: the version recorded at each start, the notes bundled with the build, and the read-only document shown.</summary>
public sealed class ReleaseNotesFilesTests
{
    private static AppPaths PathsIn(TempDirectory temp) => AppPaths.Resolve(temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders"));

    [Fact]
    public void The_last_run_version_is_none_until_written_then_read_back()
    {
        using var temp = new TempDirectory();
        var store = new LastRunVersionStore(PathsIn(temp));

        Assert.Null(store.Read());
        Assert.True(store.Write("0.9.1+abc"));
        Assert.Equal("0.9.1+abc", store.Read());
        Assert.True(store.Write("0.9.2"));
        Assert.Equal("0.9.2", store.Read());
    }

    [Fact]
    public void A_damaged_last_run_file_reads_as_none()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Directory.CreateDirectory(paths.StateDirectory);
        File.WriteAllText(paths.LastRunVersionFile, "not a version");

        Assert.Null(new LastRunVersionStore(paths).Read());
    }

    [Fact]
    public void Bundled_notes_are_read_from_the_application_folder_and_absent_in_a_dev_build()
    {
        using var temp = new TempDirectory();
        string app = Path.Combine(temp.Path, "app");
        Directory.CreateDirectory(app);
        var files = new ReleaseNotesFiles(PathsIn(temp), app);
        Assert.Null(files.ReadBundled());

        File.WriteAllText(Path.Combine(app, ReleaseNotesFiles.BundledFileName), "# Folio 0.9.2\n\nHello.");

        Assert.Equal("# Folio 0.9.2\n\nHello.", files.ReadBundled());
    }

    [Fact]
    public void Blank_or_oversized_bundled_notes_count_as_none()
    {
        using var temp = new TempDirectory();
        var files = new ReleaseNotesFiles(PathsIn(temp), temp.Path);
        string path = Path.Combine(temp.Path, ReleaseNotesFiles.BundledFileName);

        File.WriteAllText(path, "  \n");
        Assert.Null(files.ReadBundled());

        File.WriteAllText(path, new string('x', ReleaseNotes.MaxMarkdownLength + 1));
        Assert.Null(files.ReadBundled());
    }

    [Fact]
    public void The_document_is_written_read_only_and_can_be_replaced_by_the_next_version_of_it()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        var files = new ReleaseNotesFiles(paths, temp.Path);

        string? first = files.Materialize("0.9.2", "# one");
        Assert.NotNull(first);
        Assert.StartsWith(paths.ReleaseNotesDirectory, first, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.GetAttributes(first).HasFlag(FileAttributes.ReadOnly));
        Assert.Equal("# one", File.ReadAllText(first));

        string? second = files.Materialize("0.9.2", "# two");
        Assert.Equal(first, second);
        Assert.Equal("# two", File.ReadAllText(second!));
        Assert.True(File.GetAttributes(second!).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void Unsafe_name_characters_never_leave_the_notes_folder()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        var files = new ReleaseNotesFiles(paths, temp.Path);

        string? path = files.Materialize(@"..\..\evil:name", "x");

        Assert.NotNull(path);
        Assert.Equal(paths.ReleaseNotesDirectory, Path.GetDirectoryName(path), ignoreCase: true);
    }

    [Fact]
    public void Only_documents_in_the_release_notes_folder_count_as_Folios_own()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        var files = new ReleaseNotesFiles(paths, temp.Path);

        Assert.True(files.IsReleaseNotesFile(files.Materialize("0.9.2", "x")));
        Assert.True(files.IsReleaseNotesFile(Path.Combine(paths.ReleaseNotesDirectory, "..", "ReleaseNotes", "a.md")));
        Assert.False(files.IsReleaseNotesFile(Path.Combine(temp.Path, "mine.md")));
        Assert.False(files.IsReleaseNotesFile(paths.ReleaseNotesDirectory + "-other" + Path.DirectorySeparatorChar + "a.md")); // a sibling with the same prefix
        Assert.False(files.IsReleaseNotesFile(null));
        Assert.False(files.IsReleaseNotesFile(""));
    }
}

