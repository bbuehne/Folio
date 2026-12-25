using System.Diagnostics;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Every file Folio ships carries the same product name and publisher (src/Directory.Build.props). Code signing relies on
/// it: SignPath's metadata restrictions require the product name to be the project name (docs/CODE_SIGNING_POLICY.md).
/// Reads the built files of the solution build, like the reference rules do.
/// </summary>
public sealed class FileMetadataTests
{
    public static TheoryData<string, string, string> ShippedFiles => new()
    {
        { "Folio.App.Wpf", "Folio.exe", "Folio" },
        { "Folio.App.Wpf", "Folio.dll", "Folio" },
        { "Folio.Cli", "folio.exe", "Folio command line" },
        { "Folio.PreviewHandler", "Folio.PreviewHandler.exe", "Folio Explorer preview handler" },
        { "Folio.Setup", "Folio-Setup.exe", "Folio Setup" },
        { "Folio.Core", "Folio.Core.dll", "Folio core library" },
        { "Folio.ViewModels", "Folio.ViewModels.dll", "Folio view models" },
    };

    [Theory]
    [MemberData(nameof(ShippedFiles))]
    public void Shipped_file_names_Folio_as_product_and_publisher(string project, string fileName, string description)
    {
        ArchitectureRules.SkipUnlessBuiltHere(project);
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(FindBuiltFile(project, fileName));

        Assert.Equal("Folio", info.ProductName);
        Assert.Equal("Folio contributors", info.CompanyName);
        Assert.Equal(description, info.FileDescription);
        Assert.StartsWith("Copyright (c) 2026 bbuehne", info.LegalCopyright, StringComparison.Ordinal);
    }

    private static string FindBuiltFile(string project, string fileName)
    {
        string configuration = ArchitectureRules.BuildConfiguration;
        string binDir = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", project, "bin", configuration);
        string[] candidates = Directory.Exists(binDir)
            ? Directory.GetFiles(binDir, fileName, SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "publish" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .ToArray()
            : [];
        Assert.True(candidates.Length > 0,
            $"{fileName} was not found under '{binDir}'. Build the solution first: dotnet build Folio.slnx -c {configuration}");
        return candidates.OrderByDescending(File.GetLastWriteTimeUtc).First();
    }
}
