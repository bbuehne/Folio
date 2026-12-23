using Folio.Core.Paths;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0010, 0700: the Velopack layout, when Velopack runs at all, and that no data lives in the install root.</summary>
public sealed class InstallLayoutTests
{
    private const string Local = @"C:\Users\someone\AppData\Local";
    private const string Roaming = @"C:\Users\someone\AppData\Roaming";

    private static AppPaths RealProfile() =>
        AppPaths.Resolve(mac: false, null, _ => null, f => f == Environment.SpecialFolder.LocalApplicationData ? Local : Roaming);

    [Fact]
    public void An_exe_in_current_next_to_Update_exe_is_installed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        string root = Path.Combine(Local, "FolioApp");
        string? detected = InstallLayout.Detect(Path.Combine(root, "current", "Folio.exe"), p => p == Path.Combine(root, "Update.exe"));
        Assert.Equal(root, detected);
    }

    [Fact]
    public void A_current_folder_without_Update_exe_is_not_an_install()
    {
        Assert.Null(InstallLayout.Detect(@"C:\dev\current\Folio.exe", _ => false));
    }

    [Theory]
    [InlineData(@"C:\dev\Folio\src\Folio.App.Wpf\bin\Debug\net10.0-windows\Folio.exe")]
    [InlineData(@"C:\Users\someone\AppData\Local\FolioApp\Folio.exe")] // the root stub, not current\
    [InlineData("Folio.exe")] // not fully qualified
    [InlineData("")]
    [InlineData(null)]
    public void Other_locations_are_not_installs(string? exePath)
    {
        // Even when an Update.exe "exists" everywhere, only an exe directly in a current\ folder counts.
        Assert.Null(InstallLayout.Detect(exePath, _ => true));
    }

    [Fact]
    public void Velopack_startup_runs_for_installs_and_for_every_hook_but_not_for_dev_or_test_starts()
    {
        Assert.True(InstallLayout.ShouldRunVelopackStartup([], @"C:\x\FolioApp"));
        Assert.True(InstallLayout.ShouldRunVelopackStartup(["--veloapp-install", "1.0.0"], null));
        Assert.True(InstallLayout.ShouldRunVelopackStartup(["--veloapp-uninstall"], null));
        Assert.True(InstallLayout.ShouldRunVelopackStartup(["--veloapp-updated", "1.0.1"], null));
        Assert.False(InstallLayout.ShouldRunVelopackStartup([], null));
        Assert.False(InstallLayout.ShouldRunVelopackStartup(["--data-dir", @"C:\t", "--automation"], null));
        Assert.False(InstallLayout.ShouldRunVelopackStartup(["notes.md"], null));
    }

    [Fact]
    public void No_Folio_data_path_lies_inside_the_default_install_root()
    {
        // ADR 0010: Velopack deletes the whole install root on uninstall.
        string installRoot = InstallLayout.DefaultInstallRoot(Local);
        Assert.Equal(Path.Combine(Local, "FolioApp"), installRoot);

        Assert.Empty(InstallLayout.DataPathsInside(RealProfile(), installRoot));
    }

    [Fact]
    public void The_check_would_catch_a_pack_id_equal_to_the_data_folder()
    {
        // Proves the test above can fail: with packId "Folio" the install root would hold hot-exit buffers and settings.
        IReadOnlyList<string> inside = InstallLayout.DataPathsInside(RealProfile(), Path.Combine(Local, "Folio"));
        Assert.Contains(RealProfile().HotExitDirectory, inside);
        Assert.Contains(RealProfile().CacheDirectory, inside);
    }

    [Theory]
    [InlineData(@"C:\a\Folio", @"C:\a\FolioApp", false)] // a shared name prefix is not containment
    [InlineData(@"C:\a\FolioApp\current", @"C:\a\FolioApp", true)]
    [InlineData(@"C:\a\folioapp", @"C:\A\FolioApp\", true)]
    [InlineData(@"C:\a", @"C:\a\FolioApp", false)]
    public void Containment_is_by_path_segment_and_case_insensitive(string path, string root, bool expected)
    {
        Assert.Equal(expected, InstallLayout.IsSameOrInside(TestPath.Here(path), TestPath.Here(root)));
    }

    [Fact]
    public void The_exe_and_the_command_folder_live_in_current_so_their_paths_survive_updates()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Installed copies, PATH and the shell integration are Windows features.");

        string root = @"C:\Users\A B\AppData\Local\FolioApp";
        Assert.Equal(root + @"\current\Folio.exe", InstallLayout.CurrentExePath(root));
        Assert.Equal(root + @"\current\bin", InstallLayout.CommandFolderPath(root));
        Assert.Equal(InstallLayout.CurrentExePath(root), InstallLayout.CurrentExePath(root + @"\"));
        // Detect() finds the same root from the exe the associations start.
        Assert.Equal(root, InstallLayout.Detect(InstallLayout.CurrentExePath(root), p => p == root + @"\Update.exe"));
    }
}
