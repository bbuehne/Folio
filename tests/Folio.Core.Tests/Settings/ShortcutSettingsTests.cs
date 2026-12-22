using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Settings;

/// <summary><c>keyboard.shortcuts</c> (folio-cb6, ADR 0866): read entry by entry, and written back without losing what this Folio does not understand.</summary>
public sealed class ShortcutSettingsTests
{
    private const string Key = "keyboard.shortcuts";

    private static string Shortcuts(TempSettingsDir dir) =>
        Read(dir)["keyboard"]!["shortcuts"]!.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static JsonNode Read(TempSettingsDir dir) => JsonNode.Parse(File.ReadAllText(dir.Paths.SettingsFile))!;

    [Fact]
    public void The_default_is_empty()
    {
        using var dir = new TempSettingsDir();
        using var store = new SettingsStore(dir.Paths);
        Assert.Empty(store.Current.Keyboard.Shortcuts);
        Assert.True(SettingsStore.IsDefault(store.Current, Key));
        Assert.Contains(Key, SettingsStore.Keys);
    }

    [Fact]
    public void A_change_is_written_by_command_id_and_read_again()
    {
        using var dir = new TempSettingsDir();
        using (var store = new SettingsStore(dir.Paths))
        {
            Assert.True(store.Update(s => s with { Keyboard = new KeyboardSettings { Shortcuts = ShortcutOverrides.Empty.With("file.save", "Ctrl+Alt+K").With("view.cycle", ShortcutOverrides.None) } }).Success);
        }

        Assert.Equal("""{"file.save":"Ctrl+Alt+K","view.cycle":"none"}""", Shortcuts(dir));
        Assert.Contains("\"Ctrl+Alt+K\"", File.ReadAllText(dir.Paths.SettingsFile), StringComparison.Ordinal); // readable in the file, not \u002B
        using var again = new SettingsStore(dir.Paths);
        Assert.Equal("Ctrl+Alt+K", again.Current.Keyboard.Shortcuts.Find("file.save")!.Value.Value);
        Assert.Equal(2, again.Current.Keyboard.Shortcuts.Count);
        Assert.Empty(again.Diagnostics);
    }

    [Fact]
    public void Unknown_ids_and_values_that_are_no_text_survive_a_change_of_another_entry()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "keyboard": { "layout": "x", "shortcuts": { "z.future": "Hyper+Q", "file.new": 7, "file.open": { "a": [1, null] }, "file.close": null } }, "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.Equal(ThemeMode.Dark, store.Current.Theme); // nothing else is lost
        Assert.Empty(store.Diagnostics);

        Assert.True(store.Update(s => s with { Keyboard = new KeyboardSettings { Shortcuts = s.Keyboard.Shortcuts.With("file.save", "Ctrl+J") } }).Success);

        Assert.Equal(
            """{"z.future":"Hyper+Q","file.new":7,"file.open":{"a":[1,null]},"file.close":null,"file.save":"Ctrl+J"}""",
            Shortcuts(dir));
        Assert.Equal("x", (string?)Read(dir)["keyboard"]!["layout"]);
    }

    [Fact]
    public void A_value_that_is_no_object_is_reported_and_other_settings_stay()
    {
        using var dir = new TempSettingsDir();
        dir.WriteSettings("""{ "keyboard": { "shortcuts": ["Ctrl+S"] }, "theme": "dark" }""");
        using var store = new SettingsStore(dir.Paths);
        Assert.Equal(ThemeMode.Dark, store.Current.Theme);
        Assert.Empty(store.Current.Keyboard.Shortcuts);
        Assert.Contains(store.Diagnostics, d => d.ToString()!.Contains(Key, StringComparison.Ordinal));
    }

    [Fact]
    public void Two_sets_with_the_same_entries_are_equal_in_any_order()
    {
        ShortcutOverrides a = ShortcutOverrides.Empty.With("a", "Ctrl+A").With("b", "none");
        ShortcutOverrides b = ShortcutOverrides.Empty.With("b", "none").With("a", "Ctrl+A");
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, b.With("a", "Ctrl+B"));
        Assert.NotEqual(a, a.Without("b"));
        Assert.Same(ShortcutOverrides.Empty, a.Without("a").Without("b"));
    }
}
