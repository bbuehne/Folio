namespace Folio.PreviewHandler.Tests.Infrastructure;

/// <summary>Where the tests find the repo, the web build, fixtures and the handler exe.</summary>
internal static class TestPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>src/Folio.Web/dist: the built web layer (built by the App.Wpf build or <c>pnpm run build</c>).</summary>
    public static string WebDist
    {
        get
        {
            string dist = Path.Combine(RepoRoot, "src", "Folio.Web", "dist");
            if (!File.Exists(Path.Combine(dist, "explorer-preview.html")))
            {
                throw new InvalidOperationException($"{dist}\\explorer-preview.html is missing: build the web layer first (dotnet build Folio.slnx, or pnpm --dir src/Folio.Web run build).");
            }

            return dist;
        }
    }

    /// <summary>
    /// The handler under test: <c>FOLIO_PREVIEW_HANDLER_UNDER_TEST</c> (a published handler, for example
    /// artifacts\publish\win-x64\Folio.PreviewHandler.exe, which then uses its own web\ folder), else the apphost copied
    /// next to the tests (project reference) with the repo's web build.
    /// </summary>
    public static string HandlerExe { get; } =
        Environment.GetEnvironmentVariable("FOLIO_PREVIEW_HANDLER_UNDER_TEST") is { Length: > 0 } published
            ? Path.GetFullPath(published)
            : Path.Combine(AppContext.BaseDirectory, "Folio.PreviewHandler.exe");

    /// <summary>True when testing a published handler: it finds its page in its own web\ folder.</summary>
    public static bool IsPublished => !string.Equals(Path.GetDirectoryName(HandlerExe), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies <c>fixtures/&lt;relative&gt;</c> (and, with <paramref name="withFolder"/>, its whole folder) to a new temporary
    /// folder and returns the copy's path. Fixtures are never opened in place (CLAUDE.md).
    /// </summary>
    public static string CopyFixture(string relative, bool withFolder = false)
    {
        string source = Path.Combine(RepoRoot, "fixtures", relative);
        string target = Path.Combine(Path.GetTempPath(), "folio-preview-tests", "fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        if (withFolder)
        {
            string folder = Path.GetDirectoryName(source)!;
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(target, Path.GetRelativePath(folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            return Path.Combine(target, Path.GetFileName(source));
        }

        string copy = Path.Combine(target, Path.GetFileName(source));
        File.Copy(source, copy);
        return copy;
    }

    /// <summary>A new file with <paramref name="bytes"/> in a temporary folder.</summary>
    public static string TempFile(string name, byte[] bytes)
    {
        string folder = Path.Combine(Path.GetTempPath(), "folio-preview-tests", "files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root not found above " + AppContext.BaseDirectory);
    }
}
