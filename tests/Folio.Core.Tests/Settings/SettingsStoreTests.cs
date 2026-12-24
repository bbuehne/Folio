using System.Text.Json.Nodes;
using Xunit;
using Folio.Core.Changes;
using Folio.Core.Settings;

namespace Folio.Core.Tests.Settings;

public sealed class SettingsStoreTests
{
    /// <summary>folio-ij6: a virus scanner opens a file just saved, for a moment and without sharing it. The next change must not be refused.</summary>
    [Fact]
    public void A_settings_file_that_another_program_holds_for_a_moment_is_tried_again()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that another program has open.");
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "light" }""");
        FileStream? held = null;
        int waits = 0;
        using var store = new SettingsStore(dir.Paths, new SettingsStoreOptions
        {
            TransientPause = _ =>
            {
                waits++;
                held?.Dispose();
            },
        });

        held = new FileStream(dir.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None);
        SettingsUpdateResult result = store.Update(s => s with { Theme = ThemeMode.Dark });
        held.Dispose();

        Assert.True(result.Success, result.Error);
        Assert.Equal(1, waits);
        Assert.Contains("dark", File.ReadAllText(dir.SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void NoFile_GivesDocumentedDefaults_AndCreatesNothing()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        FolioSettings s = store.Current;
        Assert.Equal(ThemeMode.System, s.Theme);
        Assert.Equal(WatchMode.Live, s.WatchModeDefault);
        Assert.True(s.HotExit);
        Assert.False(s.Autosave.Enabled);
        Assert.Equal(1000, s.Autosave.DelayMs);
        Assert.False(s.Markdown.AllowRemoteContent);
        Assert.True(s.Markdown.CustomCss);
        Assert.True(s.Html.ScriptsEnabledByDefault);
        Assert.False(s.Html.AllowRemoteContent);
        Assert.True(s.Editor.WordWrap);
        Assert.False(s.Editor.Minimap);
        Assert.True(s.Editor.LineNumbers);
        Assert.Equal(14, s.Editor.FontSize);
        Assert.Equal(1.0, s.Editor.Zoom);
        Assert.Equal(5L * 1024 * 1024, s.LargeFile.PreviewThresholdBytes);
        Assert.False(s.FileAssociations.Markdown);
        Assert.False(s.FileAssociations.Html);
        Assert.False(s.FileAssociations.Latex); // off by default (ADR 0828)
        Assert.False(s.FileAssociations.Text); // off by default (ADR 0839)
        Assert.Equal(FolioSettings.Defaults, s);
        Assert.Empty(store.Diagnostics);
        Assert.False(File.Exists(dir.SettingsFile));
        Assert.False(Directory.Exists(dir.SettingsDirectory));
    }

    [Fact]
    public void PartialFile_MergesWithDefaults()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 1, "theme": "Dark", "editor": { "fontSize": 20 }, "autosave": { "enabled": true } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        Assert.Equal(20, store.Current.Editor.FontSize);
        Assert.True(store.Current.Editor.WordWrap);
        Assert.True(store.Current.Autosave.Enabled);
        Assert.Equal(1000, store.Current.Autosave.DelayMs);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void InvalidValues_FallBackPerKey_AndAreReportedNotThrown()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""
            {
              "theme": "purple",
              "hotExit": false,
              "autoReloadWhenClean": "yes",
              "editor": { "fontSize": 1000, "zoom": "big", "minimap": true, "lineNumbers": 1 },
              "autosave": { "delayMs": 1.5 },
              "largeFile": { "previewThresholdBytes": -5 }
            }
            """);
        using var store = new SettingsStore(dir.Paths);

        FolioSettings s = store.Current;
        Assert.False(s.HotExit);
        Assert.True(s.Editor.Minimap);
        Assert.Equal(ThemeMode.System, s.Theme);
        Assert.Equal(WatchMode.Live, s.WatchModeDefault);
        Assert.Equal(14, s.Editor.FontSize);
        Assert.Equal(1.0, s.Editor.Zoom);
        Assert.True(s.Editor.LineNumbers);
        Assert.Equal(1000, s.Autosave.DelayMs);
        Assert.Equal(5L * 1024 * 1024, s.LargeFile.PreviewThresholdBytes);

        string?[] keys = [.. store.Diagnostics.Select(d => d.Key).Order()];
        Assert.Equal(
            ["autosave.delayMs", "editor.fontSize", "editor.lineNumbers", "editor.zoom", "largeFile.previewThresholdBytes", "theme"],
            keys);
        Assert.All(store.Diagnostics, d =>
        {
            Assert.Equal(SettingsDiagnosticSeverity.Warning, d.Severity);
            Assert.Equal(SettingsDiagnosticCode.InvalidValue, d.Code);
        });
    }

    [Fact]
    public void ParentOfWrongType_DefaultsItsKeys_WithOneDiagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "editor": 5, "hotExit": false }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(FolioSettings.Defaults.Editor, store.Current.Editor);
        Assert.False(store.Current.HotExit);
        SettingsDiagnostic d = Assert.Single(store.Diagnostics);
        Assert.Equal("editor", d.Key);
    }

    [Fact]
    public void CommentsTrailingCommasAndBom_AreAccepted()
    {
        using var dir = new TempSettingsDir();
        Directory.CreateDirectory(dir.SettingsDirectory);
        string text = """
            // my settings
            {
              /* block */ "theme": "light", // trailing comment
              "editor": { "fontSize": 18, },
            }
            """;
        File.WriteAllBytes(dir.SettingsFile, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(text)]);
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ThemeMode.Light, store.Current.Theme);
        Assert.Equal(18, store.Current.Editor.FontSize);
        Assert.Empty(store.Diagnostics);
    }

    [Fact]
    public void InvalidJsonAtStartup_GivesDefaultsAndDiagnostic_AndFileIsNeverRewritten()
    {
        using var dir = new TempSettingsDir();
        const string broken = "{ \"theme\": \"dark\", ";
        dir.WriteSettings(broken);
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(FolioSettings.Defaults, store.Current);
        SettingsDiagnostic d = Assert.Single(store.Diagnostics);
        Assert.Equal(SettingsDiagnosticCode.InvalidJson, d.Code);
        Assert.Equal(SettingsDiagnosticSeverity.Error, d.Severity);

        SettingsUpdateResult result = store.Update(s => s with { Theme = ThemeMode.Dark });
        Assert.False(result.Success);
        Assert.False(result.Written);
        Assert.Contains("untouched", result.Error);
        Assert.Equal(broken, dir.ReadSettings());
        Assert.Equal([Path.GetFileName(dir.SettingsFile)], dir.SettingsDirectoryFiles());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n")]
    [InlineData("[1, 2]")]
    [InlineData("42")]
    public void EmptyOrNonObjectRoot_IsInvalidJson(string content)
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings(content);
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(SettingsDiagnosticCode.InvalidJson, Assert.Single(store.Diagnostics).Code);
        Assert.Equal(content, dir.ReadSettings());
    }

    [Fact]
    public void Update_PreservesUnknownKeysAndOtherUserKeys_AndRewritesOnlyChangedKey()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""
            {
              "schemaVersion": 1,
              "zzzFutureFeature": { "nested": [1, 2, 3] },
              "theme": "light",
              "editor": { "fontSize": 20, "somethingNew": "keep me" },
              "hotExit": false
            }
            """);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { Editor = s.Editor with { Minimap = true } });

        Assert.True(result.Success);
        Assert.True(result.Written);
        JsonNode root = JsonNode.Parse(dir.ReadSettings())!;
        Assert.Equal(1, (int)root["schemaVersion"]!);
        Assert.Equal("light", (string)root["theme"]!);
        Assert.False((bool)root["hotExit"]!);
        Assert.Equal(20, (int)root["editor"]!["fontSize"]!);
        Assert.Equal("keep me", (string)root["editor"]!["somethingNew"]!);
        Assert.True((bool)root["editor"]!["minimap"]!);
        Assert.Equal(3, root["zzzFutureFeature"]!["nested"]!.AsArray().Count);
        // Keys the user did not change, and defaults they never set, are not added.
        Assert.Null(root["autosave"]);
        Assert.Null(root["editor"]!["wordWrap"]);
        Assert.True(store.Current.Editor.Minimap);
        Assert.Equal(20, store.Current.Editor.FontSize);
    }

    [Fact]
    public void Update_WithNoChange_WritesNothing_EvenWhenFileIsMissing()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { Theme = ThemeMode.System });

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void Update_CreatesFileAtomically_LeavingNoTempFiles()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        Assert.True(store.Update(s => s with { Theme = ThemeMode.Dark }).Written);
        Assert.True(store.Update(s => s with { Editor = s.Editor with { Zoom = 1.5 } }).Written);
        Assert.True(store.Update(s => s with { FileAssociations = s.FileAssociations with { Markdown = true } }).Written);

        Assert.Equal(["settings.json"], dir.SettingsDirectoryFiles());
        JsonNode root = JsonNode.Parse(dir.ReadSettings())!;
        Assert.Equal("dark", (string)root["theme"]!);
        Assert.Equal(1.5, (double)root["editor"]!["zoom"]!);
        Assert.True((bool)root["fileAssociations"]!["markdown"]!);
        Assert.Equal(FolioSettings.CurrentSchemaVersion, (int)root["schemaVersion"]!);
    }

    [Fact]
    public void Update_RaisesChanged_WithOldNewSourceAndKeys()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        using var recorder = new StoreRecorder(store);

        store.Update(s => s with { Theme = ThemeMode.Dark, Editor = s.Editor with { FontSize = 16 } });

        SettingsChangedEventArgs e = Assert.Single(recorder.Changes);
        Assert.Equal(ThemeMode.System, e.OldSettings.Theme);
        Assert.Equal(ThemeMode.Dark, e.NewSettings.Theme);
        Assert.Equal(SettingsChangeSource.Update, e.Source);
        Assert.Equal(["theme", "editor.fontSize"], e.ChangedKeys);
    }

    [Fact]
    public void Update_RejectsOutOfRangeValues_AndWritesNothing()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.Update(s => s with { Editor = s.Editor with { FontSize = 1000, Zoom = double.NaN } });

        Assert.False(result.Success);
        Assert.Contains("editor.fontSize", result.Error);
        Assert.Contains("editor.zoom", result.Error);
        Assert.False(File.Exists(dir.SettingsFile));
        Assert.Equal(14, store.Current.Editor.FontSize);
    }

    [Fact]
    public void Update_WhenAnotherProgramHoldsTheFileWithoutDeleteSharing_FailsCleanly()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "light" }""");
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result;
        using (HeldFile.AgainstReplacing(dir.SettingsFile, FileShare.Read))
        {
            result = store.Update(s => s with { Theme = ThemeMode.Dark });
        }

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal(["settings.json"], dir.SettingsDirectoryFiles());
        Assert.Equal(ThemeMode.Light, store.Current.Theme);
        Assert.True(store.Update(s => s with { Theme = ThemeMode.Dark }).Success);
    }

    [Fact]
    public void ConcurrentUpdates_AreSerialized_AndLeaveAValidFileAndNoTempFiles()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        int failures = 0;

        Parallel.For(0, 40, i =>
        {
            SettingsUpdateResult r = store.Update(s => s with { Editor = s.Editor with { FontSize = 6 + i } });
            if (!r.Success)
            {
                Interlocked.Increment(ref failures);
            }
        });

        Assert.Equal(0, failures);
        Assert.Equal(["settings.json"], dir.SettingsDirectoryFiles());
        using var reread = new SettingsStore(dir.Paths);
        Assert.Equal(store.Current, reread.Current);
        Assert.Empty(reread.Diagnostics);
    }

    // ---- migration ----

    [Fact]
    public void FileWithoutSchemaVersion_IsVersion0_AndLoadsWithTheBuiltInChain()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        Assert.Empty(store.Diagnostics);
        Assert.Equal("""{ "theme": "dark" }""", dir.ReadSettings());

        store.Update(s => s with { HotExit = false });
        Assert.Equal(FolioSettings.CurrentSchemaVersion, (int)JsonNode.Parse(dir.ReadSettings())!["schemaVersion"]!);
    }

    [Fact]
    public void Migration_FromSyntheticV0Layout_MovesKeysIntoTheCurrentShape()
    {
        // A made-up v0 layout (flat keys) exercises the migration hook; Folio never shipped this layout.
        SettingsMigration v0ToV1 = new(0, root =>
        {
            if (root["legacyWrap"] is JsonNode wrap)
            {
                root.Remove("legacyWrap");
                SettingsSchemaTestAccess.Set(root, "editor", "wordWrap", wrap.DeepClone());
            }

            if (root["legacyFont"] is JsonNode font)
            {
                root.Remove("legacyFont");
                SettingsSchemaTestAccess.Set(root, "editor", "fontSize", font.DeepClone());
            }
        });
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "legacyWrap": false, "legacyFont": 22, "keepMe": 1 }""");
        using var store = new SettingsStore(dir.Paths, new SettingsStoreOptions { Migrations = [v0ToV1] });

        Assert.False(store.Current.Editor.WordWrap);
        Assert.Equal(22, store.Current.Editor.FontSize);
        Assert.Empty(store.Diagnostics);
        Assert.Contains("legacyWrap", dir.ReadSettings()); // reading never rewrites the file

        Assert.True(store.Update(s => s with { Theme = ThemeMode.Light }).Written);
        JsonNode root = JsonNode.Parse(dir.ReadSettings())!;
        Assert.Null(root["legacyWrap"]);
        Assert.Null(root["legacyFont"]);
        Assert.Equal(1, (int)root["keepMe"]!);
        Assert.Equal(1, (int)root["schemaVersion"]!);
        Assert.False((bool)root["editor"]!["wordWrap"]!);
        Assert.Equal(22, (int)root["editor"]!["fontSize"]!);
        Assert.Equal("light", (string)root["theme"]!);
    }

    [Fact]
    public void Migration_ThatThrows_OrIsMissing_IsAFileLevelDiagnostic_AndFileIsUntouched()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "dark" }""");

        using (var throwing = new SettingsStore(dir.Paths, new SettingsStoreOptions
        {
            Migrations = [new SettingsMigration(0, _ => throw new InvalidOperationException("boom"))],
        }))
        {
            SettingsDiagnostic d = Assert.Single(throwing.Diagnostics);
            Assert.Equal(SettingsDiagnosticCode.MigrationFailed, d.Code);
            Assert.Contains("boom", d.Message);
            Assert.Equal(FolioSettings.Defaults, throwing.Current);
            Assert.False(throwing.Update(s => s with { HotExit = false }).Success);
        }

        using var missing = new SettingsStore(dir.Paths, new SettingsStoreOptions { Migrations = [] });
        Assert.Equal(SettingsDiagnosticCode.MigrationFailed, Assert.Single(missing.Diagnostics).Code);
        Assert.Equal("""{ "theme": "dark" }""", dir.ReadSettings());
    }

    [Fact]
    public void NewerSchemaVersion_IsReadBestEffort_ReportedAsInfo_AndNotDowngradedOnWrite()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "schemaVersion": 99, "theme": "dark", "fromTheFuture": true }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        SettingsDiagnostic d = Assert.Single(store.Diagnostics);
        Assert.Equal(SettingsDiagnosticCode.NewerSchema, d.Code);
        Assert.Equal(SettingsDiagnosticSeverity.Info, d.Severity);

        store.Update(s => s with { HotExit = false });
        JsonNode root = JsonNode.Parse(dir.ReadSettings())!;
        Assert.Equal(99, (int)root["schemaVersion"]!);
        Assert.True((bool)root["fromTheFuture"]!);
    }
}

/// <summary>Tiny helper so the synthetic migration above can build nested objects without reaching into internals.</summary>
internal static class SettingsSchemaTestAccess
{
    public static void Set(JsonObject root, string parent, string key, JsonNode value)
    {
        if (root[parent] is not JsonObject child)
        {
            child = [];
            root[parent] = child;
        }

        child[key] = value;
    }
}
