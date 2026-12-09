namespace Folio.Core.Tests.Documents;

/// <summary>Locates the repo's fixtures and provides throwaway folders (fixtures are never written, ADR 0006).</summary>
internal static class TestFiles
{
    private static readonly Lazy<string> RepoRootLazy = new(FindRepoRoot);

    public static string RepoRoot => RepoRootLazy.Value;

    public static string EncodingFixtures => Path.Combine(RepoRoot, "fixtures", "encoding");

    public static string Fixture(params string[] parts) => Path.Combine([RepoRoot, "fixtures", .. parts]);

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "fixtures", "encoding", "MANIFEST.json")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root (fixtures/encoding/MANIFEST.json) above " + AppContext.BaseDirectory);
    }
}

/// <summary>A unique temp folder, deleted with everything in it (read-only attributes cleared first).</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "folio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>Copies a fixture into this folder and returns the copy's path.</summary>
    public string CopyFixture(string fixturePath)
    {
        string destination = File(System.IO.Path.GetFileName(fixturePath));
        System.IO.File.Copy(fixturePath, destination);
        return destination;
    }

    /// <summary>Names of every entry in the folder (to assert that no temp/backup files are left).</summary>
    public string[] Entries() => Directory.GetFileSystemEntries(Path).Select(System.IO.Path.GetFileName).OfType<string>().Order().ToArray();

    public void Dispose()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
            {
                System.IO.File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a test that failed may still hold a handle. The OS temp cleaner removes it later.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
