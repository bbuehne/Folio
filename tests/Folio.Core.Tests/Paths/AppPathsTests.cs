using Xunit;
using Folio.Core.Paths;

namespace Folio.Core.Tests.Paths;

public sealed class AppPathsTests
{
    private const string Roaming = @"C:\Users\u\AppData\Roaming";
    private const string Local = @"C:\Users\u\AppData\Local";

    private static string Folders(Environment.SpecialFolder folder) => folder switch
    {
        Environment.SpecialFolder.ApplicationData => Roaming,
        Environment.SpecialFolder.LocalApplicationData => Local,
        _ => throw new ArgumentOutOfRangeException(nameof(folder)),
    };

    private static Func<string, string?> Env(string? dataDir) =>
        name => name == AppPaths.DataDirEnvironmentVariable ? dataDir : null;

    [Fact]
    public void Default_UsesRoamingForSettingsAndLocalForState()
    {
        AppPaths paths = AppPaths.Resolve(null, Env(null), Folders);

        Assert.False(paths.IsOverridden);
        Assert.Null(paths.OverrideRoot);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\settings.json", paths.SettingsFile);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\styles", paths.StylesDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\State\session.json", paths.SessionFile);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\State\recent.json", paths.RecentFile);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\HotExit", paths.HotExitDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Logs", paths.LogsDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Crash", paths.CrashDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\WebView2\App", paths.WebView2AppDataDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\WebView2\UserContent", paths.WebView2UserContentDataDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\Tectonic", paths.TectonicDirectory);
    }

    [Fact]
    public void EnvironmentVariable_RedirectsBothRoots()
    {
        AppPaths paths = AppPaths.Resolve(null, Env(@"D:\tmp\folio-test"), Folders);

        Assert.True(paths.IsOverridden);
        Assert.Equal(@"D:\tmp\folio-test", paths.OverrideRoot);
        Assert.Equal(@"D:\tmp\folio-test\roaming\settings.json", paths.SettingsFile);
        Assert.Equal(@"D:\tmp\folio-test\local\HotExit", paths.HotExitDirectory);
    }

    [Fact]
    public void CommandLine_TakesPrecedenceOverEnvironment()
    {
        AppPaths paths = AppPaths.Resolve(@"E:\cli", Env(@"D:\env"), Folders);

        Assert.Equal(@"E:\cli\local\State\session.json", paths.SessionFile);
    }

    [Fact]
    public void BlankOverrides_AreIgnored()
    {
        AppPaths paths = AppPaths.Resolve("   ", Env(""), Folders);

        Assert.False(paths.IsOverridden);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\settings.json", paths.SettingsFile);
    }

    [Fact]
    public void Override_IsNormalized()
    {
        AppPaths paths = AppPaths.Resolve(@"  D:\tmp\a\..\b  ", Env(null), Folders);

        Assert.Equal(@"D:\tmp\b", paths.OverrideRoot);
    }

    [Theory]
    [InlineData(@"relative\dir")]
    [InlineData(@"C:relative")]
    public void RelativeOverride_IsRejected(string value)
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(() => AppPaths.Resolve(value, Env(null), Folders));
        Assert.Contains("absolute", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingKnownFolder_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => AppPaths.Resolve(null, Env(null), _ => string.Empty));
    }

    [Fact]
    public void FromEnvironment_WithCliOverride_DoesNotTouchRealFolders()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-apppaths-test");
        AppPaths paths = AppPaths.FromEnvironment(dir);

        Assert.StartsWith(Path.GetFullPath(dir), paths.SettingsFile, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(Path.Combine(dir, "roaming")), "AppPaths must not create directories.");
    }
}
