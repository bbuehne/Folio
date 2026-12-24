using System.Reflection;
using Xunit;

namespace Folio.Architecture.Tests;

internal static class ArchitectureRules
{
    /// <summary>
    /// Loads a built Folio assembly (metadata only is needed, but a normal load is fine) from
    /// <c>src/&lt;name&gt;/bin/&lt;configuration&gt;/&lt;tfm&gt;/&lt;name&gt;.dll</c>. If several target frameworks
    /// exist, the most recently written build wins.
    /// </summary>
    public static Assembly LoadFolioAssembly(string name) => LoadFolioAssembly(name, name);

    /// <summary>As <see cref="LoadFolioAssembly(string)"/> for a project whose assembly name differs from its folder name.</summary>
    public static Assembly LoadFolioAssembly(string name, string assemblyFileName)
    {
        string configuration = BuildConfiguration;

        string binDir = Path.Combine(FindRepoRoot(), "src", name, "bin", configuration);
        string[] candidates = Directory.Exists(binDir)
            ? Directory.GetFiles(binDir, assemblyFileName + ".dll", SearchOption.AllDirectories)
            : [];

        if (candidates.Length == 0)
        {
            throw new FileNotFoundException(
                $"{name}.dll was not found under '{binDir}'. Build the solution first: dotnet build Folio.slnx -c {configuration}");
        }

        string newest = candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
        return Assembly.LoadFrom(newest);
    }

    /// <summary>Skips the running test where <paramref name="project"/> is not built: Folio's programs for Windows are built on Windows
    /// only, the libraries everywhere.</summary>
    public static void SkipUnlessBuiltHere(string project) =>
        Assert.SkipUnless(OperatingSystem.IsWindows() || project is "Folio.Core" or "Folio.ViewModels", $"{project} is a program for Windows and is built there only.");

    /// <summary>The configuration this test assembly was built with (Debug or Release), to find sibling build output.</summary>
    internal static string BuildConfiguration => typeof(ArchitectureRules).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "BuildConfiguration").Value!;

    internal static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"Could not locate the repository root (global.json + src/) above '{AppContext.BaseDirectory}'.");
    }
}
