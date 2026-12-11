using System.Reflection;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Enforces docs/ARCHITECTURE.md section 1.2 item 2: plain reflection over
/// <see cref="Assembly.GetReferencedAssemblies"/>, no third-party library.
/// </summary>
public class ReferenceRulesTests
{
    // Assembly name patterns Core and ViewModels must never reference. A trailing '*' is a prefix match.
    private static readonly string[] DeniedForUiFreeLayers =
    [
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Xaml",
        "Microsoft.Web.WebView2.*",
        "Microsoft.WindowsAppSDK*",
        // Installer and updater: shell only (ADR 0700). Core holds the policy as plain code, ViewModels the IUpdateService seam.
        "Velopack*",
    ];

    [Fact]
    public void Core_references_no_Folio_assembly()
    {
        AssemblyName[] references = ArchitectureRules.LoadFolioAssembly("Folio.Core").GetReferencedAssemblies();

        string[] folioReferences = references
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("Folio.", StringComparison.Ordinal))
            .ToArray();

        Assert.True(folioReferences.Length == 0,
            $"Folio.Core must not reference any Folio.* assembly, but references: {string.Join(", ", folioReferences)}");
    }

    [Fact]
    public void Core_references_no_UI_or_WebView_assembly()
    {
        AssertNoDeniedReferences("Folio.Core");
    }

    [Fact]
    public void ViewModels_reference_no_Folio_assembly_other_than_Core()
    {
        // The C# compiler omits a reference to an assembly whose types are never used, so "references
        // Folio.Core" cannot be asserted positively until ViewModels contains code that uses Core.
        // The enforceable rule is the allowed set: Folio.Core is the only Folio.* assembly permitted.
        string[] disallowed = ArchitectureRules.LoadFolioAssembly("Folio.ViewModels")
            .GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("Folio.", StringComparison.Ordinal) && n != "Folio.Core")
            .ToArray();

        Assert.True(disallowed.Length == 0,
            $"Folio.ViewModels may reference only Folio.Core among Folio.* assemblies, but references: {string.Join(", ", disallowed)}");
    }

    [Fact]
    public void ViewModels_reference_no_UI_or_WebView_assembly()
    {
        AssertNoDeniedReferences("Folio.ViewModels");
    }

    [Fact]
    public void The_folio_launcher_references_no_Folio_assembly()
    {
        // src/Folio.Cli (assembly "folio") is published NativeAOT and must stay tiny and independent (ADR 0722).
        string[] folioReferences = ArchitectureRules.LoadFolioAssembly("Folio.Cli", "folio")
            .GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("Folio", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.True(folioReferences.Length == 0,
            $"The folio launcher must not reference Folio assemblies, but references: {string.Join(", ", folioReferences)}");
    }

    [Fact]
    public void The_setup_bootstrapper_references_no_Folio_assembly()
    {
        // src/Folio.Setup (assembly "Folio-Setup") runs before anything is installed, published NativeAOT (ADR 0732).
        string[] folioReferences = ArchitectureRules.LoadFolioAssembly("Folio.Setup", "Folio-Setup")
            .GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("Folio", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.True(folioReferences.Length == 0,
            $"The setup bootstrapper must not reference Folio assemblies, but references: {string.Join(", ", folioReferences)}");
    }

    // Rule: Folio.PreviewHandler references neither Folio.App.Wpf nor Folio.ViewModels.
    // Deliberately not implemented yet: the project does not exist until M7. The rule is added
    // together with the project in Beads task folio-4x5.4 (Explorer preview handler for .md);
    // see docs/ARCHITECTURE.md section 1.2 item 2.

    private static void AssertNoDeniedReferences(string assemblyName)
    {
        string[] violations = ArchitectureRules.LoadFolioAssembly(assemblyName)
            .GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => DeniedForUiFreeLayers.Any(pattern => Matches(pattern, n)))
            .ToArray();

        Assert.True(violations.Length == 0,
            $"{assemblyName} must not reference UI/WebView assemblies, but references: {string.Join(", ", violations)}");
    }

    private static bool Matches(string pattern, string name) =>
        pattern.EndsWith('*')
            ? name.StartsWith(pattern[..^1], StringComparison.Ordinal)
            : string.Equals(pattern, name, StringComparison.Ordinal);
}
