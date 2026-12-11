using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Tests.Settings;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0702: when Folio may contact the update feed. Above all: never in test, automation or dev runs.</summary>
public sealed class UpdatePolicyTests
{
    private static UpdateAvailability Evaluate(bool installed = true, bool overridden = false, bool automation = false, string? disable = null) =>
        UpdatePolicy.Evaluate(new UpdateEnvironment(installed, overridden, automation, disable));

    [Fact]
    public void An_installed_build_on_the_real_profile_may_check()
    {
        Assert.Equal(UpdateAvailability.Allowed, Evaluate());
    }

    [Fact]
    public void A_build_that_is_not_installed_never_checks()
    {
        Assert.Equal(UpdateAvailability.NotInstalled, Evaluate(installed: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_overridden_data_directory_never_checks_even_when_installed(bool installed)
    {
        Assert.Equal(UpdateAvailability.DataDirectoryOverridden, Evaluate(installed: installed, overridden: true));
        Assert.Equal(UpdateAvailability.DataDirectoryOverridden, Evaluate(installed: installed, overridden: true, automation: true, disable: "0"));
    }

    [Fact]
    public void Automation_mode_never_checks()
    {
        Assert.Equal(UpdateAvailability.AutomationMode, Evaluate(automation: true));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData(" TRUE ")]
    public void The_disable_variable_turns_checks_off(string value)
    {
        Assert.Equal(UpdateAvailability.DisabledByEnvironment, Evaluate(disable: value));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("false")]
    [InlineData("")]
    [InlineData("yes please")]
    public void Other_values_of_the_disable_variable_do_not(string value)
    {
        Assert.Equal(UpdateAvailability.Allowed, Evaluate(disable: value));
    }

    [Fact]
    public void Both_data_dir_switches_reach_the_policy_through_AppPaths()
    {
        // The real signal the shell passes: AppPaths.IsOverridden, from --data-dir or FOLIO_DATA_DIR.
        string temp = Path.Combine(Path.GetTempPath(), "folio-tests", Guid.NewGuid().ToString("N"));
        AppPaths fromCli = AppPaths.Resolve(temp, _ => null, _ => @"C:\Users\someone\AppData\Local");
        AppPaths fromEnv = AppPaths.Resolve(null, n => n == AppPaths.DataDirEnvironmentVariable ? temp : null, _ => @"C:\Users\someone\AppData\Local");
        AppPaths real = AppPaths.Resolve(null, _ => null, _ => @"C:\Users\someone\AppData\Local");

        Assert.Equal(UpdateAvailability.DataDirectoryOverridden, Evaluate(overridden: fromCli.IsOverridden));
        Assert.Equal(UpdateAvailability.DataDirectoryOverridden, Evaluate(overridden: fromEnv.IsOverridden));
        Assert.Equal(UpdateAvailability.Allowed, Evaluate(overridden: real.IsOverridden));
    }

    [Fact]
    public void The_startup_check_needs_both_permission_and_the_setting()
    {
        Assert.True(UpdatePolicy.ShouldCheckAtStartup(UpdateAvailability.Allowed, checkOnStartupSetting: true));
        Assert.False(UpdatePolicy.ShouldCheckAtStartup(UpdateAvailability.Allowed, checkOnStartupSetting: false));
        foreach (UpdateAvailability denied in Enum.GetValues<UpdateAvailability>().Where(a => a != UpdateAvailability.Allowed))
        {
            Assert.False(UpdatePolicy.ShouldCheckAtStartup(denied, checkOnStartupSetting: true), denied.ToString());
        }
    }

    [Fact]
    public void Every_reason_has_an_explanation_and_allowed_has_none()
    {
        Assert.Null(UpdatePolicy.Explain(UpdateAvailability.Allowed));
        foreach (UpdateAvailability denied in Enum.GetValues<UpdateAvailability>().Where(a => a != UpdateAvailability.Allowed))
        {
            Assert.False(string.IsNullOrWhiteSpace(UpdatePolicy.Explain(denied)), denied.ToString());
        }
    }

    [Fact]
    public void The_startup_check_setting_is_on_by_default_and_can_be_turned_off_in_the_settings_file()
    {
        // Owner decision q14 (2026-12-11): on by default; it still only checks and asks (ADR 0702, 0703).
        Assert.True(FolioSettings.Defaults.Updates.CheckOnStartup);

        using (var empty = new TempSettingsDir())
        {
            empty.WriteSettings("""{ "schemaVersion": 1 }""");
            using var store = new SettingsStore(empty.Paths);
            Assert.True(store.Current.Updates.CheckOnStartup); // a file without the key gets the default
        }

        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "updates": { "checkOnStartup": false } }""");
        using var off = new SettingsStore(dir.Paths);
        Assert.False(off.Current.Updates.CheckOnStartup);
        Assert.Empty(off.Diagnostics);
    }
}
