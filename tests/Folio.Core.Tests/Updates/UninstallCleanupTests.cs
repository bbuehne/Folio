using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0010: the uninstall hook deletes the cache folder and nothing else, within its time budget, never throwing.</summary>
public sealed class UninstallCleanupTests
{
    private static AppPaths PathsIn(TempDirectory temp) => AppPaths.Resolve(temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders"));

    private static Dictionary<string, byte[]> SeedUserData(AppPaths paths)
    {
        var files = new Dictionary<string, byte[]>
        {
            [paths.SettingsFile] = "{ \"theme\": \"Dark\" }\r\n"u8.ToArray(),
            [paths.SessionFile] = "{}"u8.ToArray(),
            [paths.RecentFile] = "[]"u8.ToArray(),
            [Path.Combine(paths.HotExitDirectory, "0123.fhx")] = [0xEF, 0xBB, 0xBF, 0x41, 0x0D, 0x0A],
            [Path.Combine(paths.LogsDirectory, "folio-20261210.log")] = "log\n"u8.ToArray(),
            [Path.Combine(paths.CrashDirectory, "crash.txt")] = "crash"u8.ToArray(),
            [Path.Combine(paths.StylesDirectory, "preview.css")] = "body{}"u8.ToArray(),
        };
        foreach ((string path, byte[] bytes) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        return files;
    }

    private static void SeedCache(AppPaths paths)
    {
        Directory.CreateDirectory(Path.Combine(paths.WebView2AppDataDirectory, "EBWebView", "Default"));
        File.WriteAllText(Path.Combine(paths.WebView2AppDataDirectory, "EBWebView", "Default", "Preferences"), "{}");
        Directory.CreateDirectory(paths.WebView2UserContentDataDirectory);
        string readOnly = Path.Combine(paths.WebView2UserContentDataDirectory, "locked-by-attribute.bin");
        File.WriteAllBytes(readOnly, [1, 2, 3]);
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
    }

    [Fact]
    public void Deletes_the_cache_and_keeps_every_byte_of_user_data()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Dictionary<string, byte[]> userData = SeedUserData(paths);
        SeedCache(paths);

        UninstallCleanupResult result = UninstallCleanup.DeleteCache(paths, installRoot: Path.Combine(temp.Path, "FolioApp"), TimeSpan.FromSeconds(5));

        Assert.True(result.Deleted, result.Error);
        Assert.Equal(1, result.Attempts);
        Assert.False(Directory.Exists(paths.CacheDirectory));
        foreach ((string path, byte[] bytes) in userData)
        {
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
    }

    [Fact]
    public void A_missing_cache_is_success()
    {
        using var temp = new TempDirectory();
        UninstallCleanupResult result = UninstallCleanup.DeleteCache(PathsIn(temp), null, TimeSpan.FromSeconds(1));
        Assert.True(result.Deleted);
    }

    [Fact]
    public void A_locked_cache_file_is_retried_until_the_budget_is_spent_then_reported_without_throwing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Dictionary<string, byte[]> userData = SeedUserData(paths);
        SeedCache(paths);
        string held = Path.Combine(paths.WebView2AppDataDirectory, "held.lock");
        var sleeps = new List<TimeSpan>();

        UninstallCleanupResult result;
        using (new FileStream(held, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            result = UninstallCleanup.DeleteCache(paths, null, TimeSpan.FromSeconds(1), sleeps.Add);
        }

        Assert.False(result.Deleted);
        Assert.True(result.Attempts >= 2, $"expected retries, got {result.Attempts}");
        Assert.Equal(result.Attempts - 1, sleeps.Count);
        Assert.NotNull(result.Error);
        foreach ((string path, byte[] bytes) in userData)
        {
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
    }

    [Fact]
    public void A_lock_released_during_the_budget_lets_the_delete_finish()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        SeedCache(paths);
        string heldPath = Path.Combine(paths.WebView2AppDataDirectory, "held.lock");
        var held = new FileStream(heldPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        // The first sleep stands for the WebView2 process exiting: the handle closes.
        UninstallCleanupResult result = UninstallCleanup.DeleteCache(paths, null, TimeSpan.FromSeconds(5), _ => held.Dispose());

        Assert.True(result.Deleted, result.Error);
        Assert.Equal(2, result.Attempts);
        Assert.False(Directory.Exists(paths.CacheDirectory));
    }

    [Fact]
    public void Refuses_when_the_data_folder_lies_inside_the_install_folder()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        SeedCache(paths);

        UninstallCleanupResult result = UninstallCleanup.DeleteCache(paths, installRoot: temp.Path, TimeSpan.FromSeconds(1));

        Assert.False(result.Deleted);
        Assert.Equal(0, result.Attempts);
        Assert.True(Directory.Exists(paths.CacheDirectory));
    }

    private static void SeedPreviewHandler(AppPaths paths)
    {
        Directory.CreateDirectory(Path.Combine(paths.PreviewHandlerWebView2Directory, "EBWebView", "Default"));
        File.WriteAllText(Path.Combine(paths.PreviewHandlerWebView2Directory, "EBWebView", "Default", "Preferences"), "{}");
        Directory.CreateDirectory(paths.PreviewHandlerLogsDirectory);
        File.WriteAllText(Path.Combine(paths.PreviewHandlerLogsDirectory, "preview-handler-20261211.log"), "log\n");
    }

    [Fact]
    public void Deletes_the_preview_handler_folder_in_LocalLow_and_keeps_user_data_and_the_cache()
    {
        // folio-4x5.18: the handler's logs and WebView2 user data live in the Low-integrity root.
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        Dictionary<string, byte[]> userData = SeedUserData(paths);
        SeedCache(paths);
        SeedPreviewHandler(paths);

        UninstallCleanupResult result = UninstallCleanup.DeletePreviewHandlerData(paths, installRoot: Path.Combine(temp.Path, "FolioApp"), TimeSpan.FromSeconds(5));

        Assert.True(result.Deleted, result.Error);
        Assert.False(Directory.Exists(paths.PreviewHandlerDirectory));
        Assert.False(Directory.Exists(paths.LowIntegrityRoot), "The emptied Folio folder in LocalLow goes too.");
        Assert.True(Directory.Exists(paths.CacheDirectory));
        foreach ((string path, byte[] bytes) in userData)
        {
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
    }

    [Fact]
    public void Keeps_other_content_of_the_Low_integrity_root()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        SeedPreviewHandler(paths);
        string other = Path.Combine(paths.LowIntegrityRoot, "Other", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "keep");

        UninstallCleanupResult result = UninstallCleanup.DeletePreviewHandlerData(paths, null, TimeSpan.Zero);

        Assert.True(result.Deleted, result.Error);
        Assert.Equal(1, result.Attempts);
        Assert.False(Directory.Exists(paths.PreviewHandlerDirectory));
        Assert.Equal("keep", File.ReadAllText(other));
    }

    [Fact]
    public void A_locked_preview_handler_file_with_no_budget_is_one_attempt_reported_without_throwing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        SeedPreviewHandler(paths);
        var sleeps = new List<TimeSpan>();

        UninstallCleanupResult result;
        using (new FileStream(Path.Combine(paths.PreviewHandlerLogsDirectory, "held.log"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            result = UninstallCleanup.DeletePreviewHandlerData(paths, null, TimeSpan.Zero, sleeps.Add);
        }

        Assert.False(result.Deleted);
        Assert.Equal(1, result.Attempts);
        Assert.Empty(sleeps);
        Assert.NotNull(result.Error);
        Assert.True(Directory.Exists(paths.LowIntegrityRoot));
    }

    [Fact]
    public void Preview_handler_cleanup_refuses_when_the_Low_root_lies_inside_the_install_folder()
    {
        using var temp = new TempDirectory();
        AppPaths paths = PathsIn(temp);
        SeedPreviewHandler(paths);

        UninstallCleanupResult result = UninstallCleanup.DeletePreviewHandlerData(paths, installRoot: temp.Path, TimeSpan.FromSeconds(1));

        Assert.False(result.Deleted);
        Assert.Equal(0, result.Attempts);
        Assert.True(Directory.Exists(paths.PreviewHandlerDirectory));
    }
}
