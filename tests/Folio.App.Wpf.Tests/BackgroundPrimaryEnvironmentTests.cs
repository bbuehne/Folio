using Folio.App.Wpf.Interop;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>What Windows really hands out for the background primary (ADR 0150 amendment, folio-9pbd).</summary>
public sealed class BackgroundPrimaryEnvironmentTests
{
    [Fact]
    public void It_is_the_users_environment_with_folios_variables_and_without_the_callers()
    {
        // Names of their own, so that no other test in this process can see or miss them.
        const string Foreign = "BACKGROUND_PRIMARY_ENVIRONMENT_TESTS";
        const string Own = "FOLIO_TEST_BACKGROUND_PRIMARY_ENVIRONMENT";
        Environment.SetEnvironmentVariable(Foreign, "the caller's");
        Environment.SetEnvironmentVariable(Own, "1");
        try
        {
            var environment = new Dictionary<string, string>(BackgroundPrimaryProcess.StartEnvironment(), StringComparer.OrdinalIgnoreCase);

            Assert.False(environment.ContainsKey(Foreign));
            Assert.Equal("1", environment[Own]);
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), environment["USERPROFILE"], ignoreCase: true);
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.Windows), environment["SystemRoot"], ignoreCase: true);
            Assert.Contains("system32", environment["Path"], StringComparison.OrdinalIgnoreCase);
            Assert.True(environment.ContainsKey("TEMP"));
            Assert.True(environment.ContainsKey("LOCALAPPDATA"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Foreign, null);
            Environment.SetEnvironmentVariable(Own, null);
        }
    }
}
