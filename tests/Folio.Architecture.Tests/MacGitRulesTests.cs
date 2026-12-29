using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>Source checks for the Git status in the Mac shell (ADR 0906): what no test of the shared code can see.</summary>
public sealed class MacGitRulesTests
{
    /// <summary>It follows the repository with the change monitor and gives each tab its reader, so it comes after the one and before the other.</summary>
    [Fact]
    public void The_git_status_starts_after_the_change_monitor_and_before_the_tabs_come_back()
    {
        string shell = File.ReadAllText(Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "MacShell.cs"));
        int git = shell.IndexOf("app.AttachGit(", StringComparison.Ordinal);

        Assert.True(git > shell.IndexOf("app.AttachSettings(", StringComparison.Ordinal));
        Assert.True(git > shell.IndexOf("app.AttachChangeMonitor(", StringComparison.Ordinal));
        Assert.True(git < shell.IndexOf("new SessionCoordinator(", StringComparison.Ordinal));
    }
}
