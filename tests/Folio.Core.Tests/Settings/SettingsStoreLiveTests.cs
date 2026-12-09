using Xunit;
using Folio.Core.Settings;

namespace Folio.Core.Tests.Settings;

/// <summary>Live reload against the real file system. Waits are on events with a timeout guard, never fixed sleeps.</summary>
public sealed class SettingsStoreLiveTests
{
    private const string DarkJson = """{ "schemaVersion": 1, "theme": "dark" }""";

    private static SettingsStoreOptions FastOptions => new() { Debounce = TimeSpan.FromMilliseconds(40) };

    /// <summary>Writes <paramref name="content"/> the way various tools save (modelled on tools/agent-sim patterns).</summary>
    private static void SaveLike(string pattern, string path, string content)
    {
        switch (pattern)
        {
            case "inplace":
                File.WriteAllText(path, content);
                break;
            case "temp-rename":
                string temp = path + ".agent.tmp";
                File.WriteAllText(temp, content);
                File.Move(temp, path, overwrite: true);
                break;
            case "delete-create":
                File.Delete(path);
                File.WriteAllText(path, content);
                break;
            case "vim":
                File.Move(path, path + "~");
                File.WriteAllText(path, content);
                File.Delete(path + "~");
                break;
            case "truncate-write":
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Flush();
                    fs.Write(System.Text.Encoding.UTF8.GetBytes(content));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null);
        }
    }

    [Theory]
    [InlineData("inplace")]
    [InlineData("temp-rename")]
    [InlineData("delete-create")]
    [InlineData("vim")]
    [InlineData("truncate-write")]
    public async Task ExternalEdit_AppliesLive_ForEachSavePattern(string pattern)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "light" }""");
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();
        Assert.Equal(ThemeMode.Light, store.Current.Theme);

        SaveLike(pattern, dir.SettingsFile, DarkJson);

        SettingsChangedEventArgs e = await recorder.WaitForChange(c => c.NewSettings.Theme == ThemeMode.Dark);
        Assert.Equal(SettingsChangeSource.ExternalEdit, e.Source);
        Assert.Equal(ThemeMode.Light, e.OldSettings.Theme);
        Assert.Equal(["theme"], e.ChangedKeys);
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
    }

    [Fact]
    public async Task FileCreatedAfterStart_InAFolderThatDidNotExist_IsPickedUp()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        Assert.False(Directory.Exists(dir.SettingsDirectory));
        store.StartWatching();
        Assert.False(File.Exists(dir.SettingsFile));

        dir.WriteSettings(DarkJson);

        await recorder.WaitForChange(c => c.NewSettings.Theme == ThemeMode.Dark);
    }

    [Fact]
    public async Task DeletingTheFile_RevertsToDefaults()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings(DarkJson);
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();

        File.Delete(dir.SettingsFile);

        await recorder.WaitForChange(c => c.NewSettings == FolioSettings.Defaults);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public async Task InvalidExternalJson_KeepsLastGood_ReportsDiagnostic_NeverTouchesTheFile_AndRecovers()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings(DarkJson);
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);

        const string broken = "{ \"theme\": \"light\", \"editor\": { ";
        dir.WriteSettings(broken);

        IReadOnlyList<SettingsDiagnostic> diagnostics =
            await recorder.WaitForDiagnostics(d => d.Any(x => x.Code == SettingsDiagnosticCode.InvalidJson));
        Assert.Equal(SettingsDiagnosticSeverity.Error, diagnostics[0].Severity);
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        Assert.Equal(broken, dir.ReadSettings());

        SettingsUpdateResult refused = store.Update(s => s with { HotExit = false });
        Assert.False(refused.Success);
        Assert.Equal(broken, dir.ReadSettings());
        Assert.Equal(["settings.json"], dir.SettingsDirectoryFiles());

        dir.WriteSettings("""{ "theme": "light" }""");
        await recorder.WaitForChange(c => c.NewSettings.Theme == ThemeMode.Light);
        await StoreRecorder.WaitUntil(() => store.Diagnostics.Count == 0);
    }

    [Fact]
    public async Task OwnWrite_IsRecognisedByHash_NoReloadAndNoLoop()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();
        int readsBefore = store.Statistics.FileReads;
        int skipsBefore = store.Statistics.UnchangedSkips;

        SettingsUpdateResult r0 = store.Update(s => s with { Theme = ThemeMode.Dark }); Assert.True(r0.Written, r0.Error);

        // The watcher sees our own replace; the debounced re-read must find the hash unchanged and skip it.
        await StoreRecorder.WaitUntil(() => store.Statistics.UnchangedSkips > skipsBefore);
        Assert.True(store.Statistics.FileReads > readsBefore);
        SettingsChangedEventArgs only = Assert.Single(recorder.Changes);
        Assert.Equal(SettingsChangeSource.Update, only.Source);
        Assert.Equal(["settings.json"], dir.SettingsDirectoryFiles());
    }

    [Fact]
    public async Task UpdateThenExternalEdit_BothApply_AndExternalKeysOutsideTheUpdateSurvive()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();

        store.Update(s => s with { Theme = ThemeMode.Dark });
        dir.WriteSettings("""{ "theme": "dark", "hotExit": false, "keepMe": 7 }""");
        await recorder.WaitForChange(c => !c.NewSettings.HotExit);

        store.Update(s => s with { Editor = s.Editor with { Minimap = true } });
        string text = dir.ReadSettings();
        Assert.Contains("\"keepMe\": 7", text);
        Assert.Contains("\"hotExit\": false", text);
        Assert.Contains("\"minimap\": true", text);
    }

    [Fact]
    public async Task FileHeldWithoutSharingDuringAnExternalWrite_IsRetriedUntilReadable()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "light" }""");
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();

        using (var held = new FileStream(dir.SettingsFile, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            held.Write(System.Text.Encoding.UTF8.GetBytes(DarkJson));
            held.Flush();
        }

        await recorder.WaitForChange(c => c.NewSettings.Theme == ThemeMode.Dark);
    }

    [Fact]
    public async Task Dispose_StopsWatching()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "light" }""");
        var disposed = new SettingsStore(dir.Paths, FastOptions);
        using var disposedRecorder = new StoreRecorder(disposed);
        disposed.StartWatching();
        disposed.Dispose();
        disposed.Dispose(); // idempotent
        Assert.Throws<ObjectDisposedException>(() => disposed.Update(s => s));
        Assert.Throws<ObjectDisposedException>(disposed.StartWatching);

        using var witness = new SettingsStore(dir.Paths, FastOptions);
        using var witnessRecorder = new StoreRecorder(witness);
        witness.StartWatching();
        dir.WriteSettings(DarkJson);
        await witnessRecorder.WaitForChange(c => c.NewSettings.Theme == ThemeMode.Dark);

        Assert.Equal(ThemeMode.Light, disposed.Current.Theme);
        Assert.Equal(0, disposedRecorder.ChangeCount);
    }

    [Fact]
    public async Task SubscriberThatThrowsOnTheWatcherThread_IsReportedThroughTheHook()
    {
        using var dir = new TempSettingsDir();
        TaskCompletionSource<Exception> failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var store = new SettingsStore(dir.Paths, new SettingsStoreOptions
        {
            Debounce = TimeSpan.FromMilliseconds(40),
            SubscriberFailed = ex => failure.TrySetResult(ex),
        });
        store.Changed += (_, _) => throw new InvalidOperationException("subscriber bug");
        store.StartWatching();

        dir.WriteSettings(DarkJson);

        Exception ex = await failure.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal("subscriber bug", ex.Message);
    }

    [Fact]
    public async Task ExternalEditWithOnlyInvalidValues_KeepsDefaultsForThoseKeys_AndReportsWarnings()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths, FastOptions);
        using var recorder = new StoreRecorder(store);
        store.StartWatching();

        dir.WriteSettings("""{ "editor": { "fontSize": "huge" }, "hotExit": false }""");

        await recorder.WaitForChange(c => !c.NewSettings.HotExit);
        IReadOnlyList<SettingsDiagnostic> d = store.Diagnostics;
        SettingsDiagnostic warning = Assert.Single(d);
        Assert.Equal("editor.fontSize", warning.Key);
        Assert.Equal(14, store.Current.Editor.FontSize);
    }
}
