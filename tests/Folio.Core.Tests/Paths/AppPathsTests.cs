using Xunit;
using Folio.Core.Paths;
using static Folio.Core.Tests.TestPath;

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows folders.");
        AppPaths paths = AppPaths.Resolve(null, Env(null), Folders);

        Assert.False(paths.IsOverridden);
        Assert.Null(paths.OverrideRoot);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\settings.json", paths.SettingsFile);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\styles", paths.StylesDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\State\session.json", paths.SessionFile);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\State\recent.json", paths.RecentFile);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\HotExit", paths.HotExitDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\History", paths.HistoryDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Comments", paths.CommentsDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Logs", paths.LogsDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Crash", paths.CrashDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\WebView2\App", paths.WebView2AppDataDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\WebView2\UserContent", paths.WebView2UserContentDataDirectory);
        Assert.Equal(@"C:\Users\u\AppData\Local\Folio\Cache\Tectonic", paths.TectonicDirectory);
    }

    [Fact]
    public void EnvironmentVariable_RedirectsBothRoots()
    {
        AppPaths paths = AppPaths.Resolve(null, Env(Here(@"D:\tmp\folio-test")), Folders);

        Assert.True(paths.IsOverridden);
        Assert.Equal(Here(@"D:\tmp\folio-test"), paths.OverrideRoot);
        Assert.Equal(Here(@"D:\tmp\folio-test\roaming\settings.json"), paths.SettingsFile);
        Assert.Equal(Here(@"D:\tmp\folio-test\local\HotExit"), paths.HotExitDirectory);
        Assert.Equal(Here(@"D:\tmp\folio-test\local\History"), paths.HistoryDirectory);
        Assert.Equal(Here(@"D:\tmp\folio-test\local\Comments"), paths.CommentsDirectory);
    }

    [Fact]
    public void CommandLine_TakesPrecedenceOverEnvironment()
    {
        AppPaths paths = AppPaths.Resolve(Here(@"E:\cli"), Env(Here(@"D:\env")), Folders);

        Assert.Equal(Here(@"E:\cli\local\State\session.json"), paths.SessionFile);
    }

    [Fact]
    public void BlankOverrides_AreIgnored()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows folders.");
        AppPaths paths = AppPaths.Resolve("   ", Env(""), Folders);

        Assert.False(paths.IsOverridden);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\settings.json", paths.SettingsFile);
    }

    [Fact]
    public void Override_IsNormalized()
    {
        AppPaths paths = AppPaths.Resolve("  " + Here(@"D:\tmp\a\..\b") + "  ", Env(null), Folders);

        Assert.Equal(Here(@"D:\tmp\b"), paths.OverrideRoot);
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

    [Fact]
    public void LowIntegrityRoot_UsesLocalAppDataLow_ForThePreviewHandler()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows folders.");
        // folio-4x5.18: the Explorer preview handler runs at Low integrity and may write only below LocalLow.
        AppPaths paths = AppPaths.Resolve(null, Env(null), Folders, () => @"D:\Profiles\u\AppData\LocalLow");

        Assert.Equal(@"D:\Profiles\u\AppData\LocalLow\Folio", paths.LowIntegrityRoot);
        Assert.Equal(@"D:\Profiles\u\AppData\LocalLow\Folio\PreviewHandler", paths.PreviewHandlerDirectory);
        Assert.Equal(@"D:\Profiles\u\AppData\LocalLow\Folio\PreviewHandler\Logs", paths.PreviewHandlerLogsDirectory);
        Assert.Equal(@"D:\Profiles\u\AppData\LocalLow\Folio\PreviewHandler\WebView2", paths.PreviewHandlerWebView2Directory);
        Assert.Equal(@"C:\Users\u\AppData\Roaming\Folio\settings.json", paths.SettingsFile); // settings are still read from the normal root
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void LowIntegrityRoot_FallsBackToTheLocalLowSiblingOfLocal(string? knownFolder)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows folders.");
        AppPaths paths = AppPaths.Resolve(null, Env(null), Folders, () => knownFolder);
        Assert.Equal(@"C:\Users\u\AppData\LocalLow\Folio", paths.LowIntegrityRoot);

        AppPaths noLookup = AppPaths.Resolve(null, Env(null), Folders);
        Assert.Equal(@"C:\Users\u\AppData\LocalLow\Folio", noLookup.LowIntegrityRoot);
    }

    [Fact]
    public void LowIntegrityRoot_FollowsTheOverride_AndNeverAsksForTheRealFolder()
    {
        AppPaths paths = AppPaths.Resolve(Here(@"D:\tmp\folio-test"), Env(null), Folders, () => throw new InvalidOperationException("must not be called"));

        Assert.Equal(Here(@"D:\tmp\folio-test\locallow"), paths.LowIntegrityRoot);
        Assert.Equal(Here(@"D:\tmp\folio-test\locallow\PreviewHandler\Logs"), paths.PreviewHandlerLogsDirectory);
        Assert.Equal(Here(@"D:\tmp\folio-test\locallow\PreviewHandler\WebView2"), paths.PreviewHandlerWebView2Directory);
    }

    [Fact]
    public void MacLayout_UsesTheLibraryFolders_AndKeepsWhatCannotBeMadeAgainOutOfTheCache()
    {
        AppPaths paths = AppPaths.ForMacLibrary("/Users/u/Library");

        Assert.False(paths.IsOverridden);
        AssertPath("/Users/u/Library/Application Support/Folio/settings.json", paths.SettingsFile);
        AssertPath("/Users/u/Library/Application Support/Folio/styles", paths.StylesDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/State/session.json", paths.SessionFile);
        AssertPath("/Users/u/Library/Application Support/Folio/HotExit", paths.HotExitDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/History", paths.HistoryDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/KeptVersions", paths.KeptVersionsDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/Crash", paths.CrashDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/ReplaceInFiles", paths.ReplaceInFilesUndoDirectory);
        AssertPath("/Users/u/Library/Application Support/Folio/LocalLow", paths.LowIntegrityRoot);
        AssertPath("/Users/u/Library/Logs/Folio", paths.LogsDirectory);
        AssertPath("/Users/u/Library/Caches/Folio/Tectonic", paths.TectonicDirectory);
        AssertPath("/Users/u/Library/Caches/Folio/Help", paths.HelpDirectory);

        static void AssertPath(string expected, string actual) => Assert.Equal(expected, actual.Replace('\\', '/'));
    }

    [Fact]
    public void OnMacOS_OnlyTheCachesFolderIsAsked_AndTheRealOnesAreInTheUsersLibrary()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The macOS folders.");

        // In a Mac Catalyst app .NET answers ApplicationData and LocalApplicationData with the Documents folder.
        AppPaths injected = AppPaths.Resolve(null, Env(null), folder =>
            folder == Environment.SpecialFolder.InternetCache ? "/c/Library/Caches" : throw new InvalidOperationException("must not be asked"));
        Assert.Equal("/c/Library/Application Support/Folio/settings.json", injected.SettingsFile);

        AppPaths real = AppPaths.Resolve(null, _ => null, Environment.GetFolderPath); // FOLIO_DATA_DIR ignored; nothing is created
        string library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");
        Assert.Equal(Path.Combine(library, "Application Support", "Folio", "settings.json"), real.SettingsFile);
        Assert.Equal(Path.Combine(library, "Caches", "Folio"), real.CacheDirectory);
    }

    [Fact]
    public void Override_HasTheSameLayoutOnEveryPlatform()
    {
        string dir = Path.Combine(Path.GetTempPath(), "folio-apppaths-test");
        AppPaths paths = AppPaths.Resolve(dir, Env(null), Folders);

        Assert.Equal(Path.Combine(dir, "local", "Logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(dir, "local", "Cache", "Tectonic"), paths.TectonicDirectory);
        Assert.Equal(Path.Combine(dir, "local", "Cache", "ReplaceInFiles"), paths.ReplaceInFilesUndoDirectory);
    }

    [Fact]
    public void KnownFolder_ResolvesTheRealLocalLowFolder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows folders.");

        // Read-only: SHGetKnownFolderPath(FOLDERID_LocalAppDataLow); nothing is created.
        AppPaths paths = AppPaths.Resolve(null, _ => null, folder => Environment.GetFolderPath(folder), KnownFolders.LocalAppDataLow); // FOLIO_DATA_DIR ignored
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Folio");

        Assert.Equal(expected, paths.LowIntegrityRoot, ignoreCase: true);
    }
}
