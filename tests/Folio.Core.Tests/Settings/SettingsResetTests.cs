using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary>
/// <see cref="SettingsStore.ResetToDefault"/>, <see cref="SettingsStore.IsDefault"/> and <see cref="SettingsStore.Keys"/>: the
/// settings window's per-setting and per-page reset (folio-5l5, ADR 0808).
/// </summary>
public sealed class SettingsResetTests
{
    [Fact]
    public void Keys_lists_every_schema_key_once_and_not_the_schema_version()
    {
        Assert.Equal(SettingsSchema.All.Select(d => d.Path), SettingsStore.Keys);
        Assert.Equal(SettingsStore.Keys.Count, SettingsStore.Keys.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(SettingsSchema.SchemaVersionKey, SettingsStore.Keys);
        Assert.Contains("editor.zoom", SettingsStore.Keys);
    }

    [Fact]
    public void IsDefault_compares_the_effective_value_with_the_default()
    {
        foreach (string key in SettingsStore.Keys)
        {
            Assert.True(SettingsStore.IsDefault(FolioSettings.Defaults, key), key);
        }

        FolioSettings changed = FolioSettings.Defaults with { Editor = FolioSettings.Defaults.Editor with { FontSize = 20 } };
        Assert.False(SettingsStore.IsDefault(changed, "editor.fontSize"));
        Assert.True(SettingsStore.IsDefault(changed, "editor.wordWrap"));
        Assert.Throws<ArgumentException>(() => SettingsStore.IsDefault(changed, "editor.nope"));
    }

    [Fact]
    public void IsDefault_is_true_for_a_key_the_file_sets_to_its_default_value()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "editor": { "fontSize": 14 } }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.True(SettingsStore.IsDefault(store.Current, "editor.fontSize"));
        Assert.True(store.IsSetInFile("editor.fontSize"));
    }

    [Fact]
    public void Reset_removes_the_key_keeps_every_other_key_in_order_and_raises_Changed()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""
            {
              "zeta": 1,
              "theme": "dark",
              "editor": { "fontSize": 20, "wordWrap": false, "custom": "x" },
              "alpha": [1, 2]
            }
            """);
        using var store = new SettingsStore(dir.Paths);
        var changes = new List<SettingsChangedEventArgs>();
        store.Changed += (_, e) => changes.Add(e);

        SettingsUpdateResult result = store.ResetToDefault("editor.fontSize");

        Assert.True(result.Success);
        Assert.True(result.Written);
        Assert.Equal(14, store.Current.Editor.FontSize);
        Assert.False(store.Current.Editor.WordWrap);
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        SettingsChangedEventArgs change = Assert.Single(changes);
        Assert.Equal(["editor.fontSize"], change.ChangedKeys);
        Assert.Equal(SettingsChangeSource.Update, change.Source);

        JsonObject root = JsonNode.Parse(dir.ReadSettings())!.AsObject();
        Assert.Equal(["zeta", "theme", "editor", "alpha", "schemaVersion"], root.Select(p => p.Key));
        Assert.Equal(["wordWrap", "custom"], root["editor"]!.AsObject().Select(p => p.Key));
        Assert.Equal("x", (string?)root["editor"]!["custom"]);
        Assert.Equal(2, root["alpha"]!.AsArray().Count);
    }

    [Fact]
    public void Reset_removes_an_object_it_leaves_empty_but_not_one_that_still_holds_unknown_keys()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "autosave": { "enabled": true, "delayMs": 2000 }, "print": { "marginMm": 5, "future": true } }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.True(store.ResetToDefault("autosave.enabled", "autosave.delayMs", "print.marginMm").Written);

        JsonObject root = JsonNode.Parse(dir.ReadSettings())!.AsObject();
        Assert.False(root.ContainsKey("autosave"));
        Assert.Equal(["future"], root["print"]!.AsObject().Select(p => p.Key));
        Assert.Equal(FolioSettings.Defaults.Autosave, store.Current.Autosave);
        Assert.Equal(FolioSettings.Defaults.Print, store.Current.Print);
    }

    [Fact]
    public void Reset_of_a_key_that_is_not_in_the_file_writes_nothing()
    {
        using var dir = new TempSettingsDir();
        const string text = "{ \"theme\": \"dark\" }";
        dir.WriteSettings(text);
        using var store = new SettingsStore(dir.Paths);
        int changes = 0;
        store.Changed += (_, _) => changes++;

        SettingsUpdateResult result = store.ResetToDefault("editor.fontSize", "editor.wordWrap");

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.Equal(text, dir.ReadSettings()); // byte for byte: no schemaVersion stamp, no reformatting
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Reset_without_a_file_does_not_create_one()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.ResetToDefault("theme");

        Assert.True(result.Success);
        Assert.False(result.Written);
        Assert.False(File.Exists(dir.SettingsFile));
    }

    [Fact]
    public void Reset_never_writes_an_unusable_file()
    {
        using var dir = new TempSettingsDir();
        const string broken = "{ \"theme\": ";
        dir.WriteSettings(broken);
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.ResetToDefault("theme");

        Assert.False(result.Success);
        Assert.Contains("cannot be used", result.Error, StringComparison.Ordinal);
        Assert.Equal(broken, dir.ReadSettings());
    }

    [Fact]
    public void Reset_removes_a_key_with_an_invalid_value_and_clears_its_diagnostic()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "editor": { "fontSize": "huge" }, "theme": "light" }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.Contains(store.Diagnostics, d => d.Key == "editor.fontSize");

        Assert.True(store.ResetToDefault("editor.fontSize").Written);

        Assert.DoesNotContain(store.Diagnostics, d => d.Key == "editor.fontSize");
        Assert.False(JsonNode.Parse(dir.ReadSettings())!.AsObject().ContainsKey("editor"));
        Assert.Equal(ThemeMode.Light, store.Current.Theme);
    }

    [Fact]
    public void Reset_keeps_a_newer_schema_version_and_stamps_an_older_file()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings($$"""{ "schemaVersion": {{FolioSettings.CurrentSchemaVersion + 5}}, "hotExit": false }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.ResetToDefault("hotExit").Written);
        }

        Assert.Equal(FolioSettings.CurrentSchemaVersion + 5, (int?)JsonNode.Parse(dir.ReadSettings())!["schemaVersion"]);

        dir.WriteSettings("""{ "hotExit": false, "theme": "dark" }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.ResetToDefault("hotExit").Written);
        }

        Assert.Equal(FolioSettings.CurrentSchemaVersion, (int?)JsonNode.Parse(dir.ReadSettings())!["schemaVersion"]);
    }

    [Fact]
    public void Reset_leaves_junk_on_the_path_alone()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "editor": 5, "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);

        SettingsUpdateResult result = store.ResetToDefault("editor.fontSize");

        Assert.True(result.Success);
        Assert.False(result.Written);
    }

    [Fact]
    public void Reset_rejects_an_unknown_key_before_reading_the_file()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);

        Assert.Throws<ArgumentException>(() => store.ResetToDefault("theme", "schemaVersion"));
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
    }

    [Fact]
    public void The_reset_file_reads_back_with_no_diagnostics()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "display": { "interfaceScale": 1.5 }, "editor": { "zoom": 1.25 } }""");
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.ResetToDefault([.. SettingsStore.Keys]).Written);
        }

        using var reread = new SettingsStore(dir.Paths);
        Assert.Empty(reread.Diagnostics);
        Assert.Equal(FolioSettings.Defaults, reread.Current);
        Assert.Equal(["schemaVersion"], JsonNode.Parse(dir.ReadSettings())!.AsObject().Select(p => p.Key));
    }
}
