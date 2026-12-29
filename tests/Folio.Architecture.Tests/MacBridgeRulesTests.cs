using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>The bridge of a Claude session is the Mac app's own program (ADR 0902). It must end before anything of the app starts.</summary>
public sealed class MacBridgeRulesTests
{
    private static readonly string App = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui");

    [Fact]
    public void Main_deals_with_the_bridge_before_anything_of_the_app()
    {
        string program = File.ReadAllText(Path.Combine(App, "Platforms", "MacCatalyst", "Program.cs"));
        int bridge = program.IndexOf("return MacSessionBridge.Run(", StringComparison.Ordinal);

        Assert.True(bridge > 0);
        foreach (string later in new[] { "FolioLogging.Create", "NSUserDefaults", "new MacShell", "SingleInstance.StartAsync", "UIApplication.Main" })
        {
            Assert.True(bridge < program.IndexOf(later, StringComparison.Ordinal), later);
        }
    }

    [Fact]
    public void The_bridge_writes_only_the_protocol_to_standard_output()
    {
        string bridge = File.ReadAllText(Path.Combine(App, "Services", "MacSessionBridge.cs"));

        Assert.DoesNotMatch(new Regex(@"Console\.(Write|Out|OpenStandard)[^;\n]*;"), bridge);
    }

    /// <summary>MacCommandLineTests check what that command is: its output is not the bridge's, and Folio gets an environment of its own.</summary>
    [Fact]
    public void The_bridge_starts_programs_only_with_the_command_from_Core()
    {
        string bridge = File.ReadAllText(Path.Combine(App, "Services", "MacSessionBridge.cs"));

        Assert.Single(Regex.Matches(bridge, @"Process\.Start\("));
        Assert.Contains("Process.Start(MacCommandLine.OpenCommand(", bridge, StringComparison.Ordinal);
        Assert.DoesNotContain("new ProcessStartInfo", bridge, StringComparison.Ordinal);
    }
}
