using Folio.Core.Integration;
using Folio.Core.Settings;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Integration;

public sealed class FileAssociationsTests
{
    private const string Exe = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\Folio.exe";
    private const string Classes = @"Software\Classes";

    private static InMemoryRegistry EmptyHive()
    {
        var registry = new InMemoryRegistry();
        registry.SeedKey(Classes);
        return registry;
    }

    [Fact]
    public void Registering_Markdown_writes_the_ProgID_OpenWithProgids_and_the_Open_with_Folio_verb_for_both_extensions()
    {
        InMemoryRegistry registry = EmptyHive();

        Assert.True(FileAssociations.Register(registry, FileAssociations.Markdown, Exe));

        Assert.Equal(RegistryData.String("Markdown document"), registry.GetValue(@"Software\Classes\Folio.Markdown", null));
        Assert.Equal(RegistryData.String("Markdown document"), registry.GetValue(@"Software\Classes\Folio.Markdown", "FriendlyTypeName"));
        // The type's own icon file beside the exe (ADR 0730); the "Open with Folio" verb keeps the app's icon.
        Assert.Equal(
            RegistryData.String(@"""C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\Assets\Markdown.ico"",0"),
            registry.GetValue(@"Software\Classes\Folio.Markdown\DefaultIcon", null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(@"Software\Classes\Folio.Markdown\shell\open\command", null));
        foreach (string ext in new[] { ".md", ".markdown" })
        {
            Assert.Equal(RegistryData.Empty, registry.GetValue($@"Software\Classes\{ext}\OpenWithProgids", "Folio.Markdown"));
            string verb = $@"Software\Classes\SystemFileAssociations\{ext}\shell\Folio.Open";
            Assert.Equal(RegistryData.String("Open with Folio"), registry.GetValue(verb, null));
            Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(verb, "Icon"));
            Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(verb + @"\command", null));

            // Never the default: the extension's own default value is not written, and UserChoice is never touched.
            Assert.Null(registry.GetValue($@"Software\Classes\{ext}", null));
        }

        Assert.DoesNotContain(registry.Keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registry.Keys, k => k.Contains(".html", StringComparison.OrdinalIgnoreCase));
        Assert.All(registry.Keys, k => Assert.StartsWith("Software", k, StringComparison.Ordinal));
    }

    [Fact]
    public void Commands_quote_an_install_path_with_spaces_and_pass_the_file_as_one_argument()
    {
        Assert.Equal("\"C:\\Users\\A B\\FolioApp\\current\\Folio.exe\" \"%1\"", FileAssociations.OpenCommand(@"C:\Users\A B\FolioApp\current\Folio.exe"));
        Assert.Equal("\"C:\\Users\\A B\\FolioApp\\current\\Folio.exe\",0", FileAssociations.IconReference(@"C:\Users\A B\FolioApp\current\Folio.exe"));
        Assert.Throws<ArgumentException>(() => FileAssociations.OpenCommand("C:\\a\"b\\Folio.exe"));
    }

    [Fact]
    public void Each_type_has_its_own_icon_file_beside_the_exe_quoted_for_paths_with_spaces()
    {
        Assert.Equal(
            "\"C:\\Users\\A B\\FolioApp\\current\\Assets\\Html.ico\",0",
            FileAssociations.TypeIconReference(FileAssociations.Html, @"C:\Users\A B\FolioApp\current\Folio.exe"));
        Assert.Equal(
            "\"C:\\Users\\A B\\FolioApp\\current\\Assets\\Markdown.ico\",0",
            FileAssociations.TypeIconReference(FileAssociations.Markdown, @"C:\Users\A B\FolioApp\current\Folio.exe"));
        Assert.Throws<ArgumentException>(() => FileAssociations.TypeIconReference(FileAssociations.Html, "Folio.exe"));
        Assert.Equal(FileAssociations.All.Count, FileAssociations.All.Select(t => t.IconFile).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void A_registration_from_before_the_type_icons_is_not_current_and_registering_updates_its_icon()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Markdown, Exe);
        registry.SetValue(@"Software\Classes\Folio.Markdown\DefaultIcon", null, RegistryData.String(FileAssociations.IconReference(Exe)));

        Assert.False(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.True(FileAssociations.Register(registry, FileAssociations.Markdown, Exe));
        Assert.Equal(
            RegistryData.String(FileAssociations.TypeIconReference(FileAssociations.Markdown, Exe)),
            registry.GetValue(@"Software\Classes\Folio.Markdown\DefaultIcon", null));
    }

    [Fact]
    public void Every_type_icon_is_in_the_app_assets_and_is_a_multi_size_ico()
    {
        foreach (FileTypeRegistration type in FileAssociations.All)
        {
            string path = Path.Combine(TestFiles.RepoRoot, "src", "Folio.App.Wpf", FileAssociations.AssetsFolder, type.IconFile);
            Assert.True(File.Exists(path), path);
            byte[] bytes = File.ReadAllBytes(path);

            // ICONDIR: reserved 0, type 1 (icon), then the image count (16 to 256 px, ADR 0730).
            Assert.Equal(0, BitConverter.ToUInt16(bytes, 0));
            Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));
            Assert.True(BitConverter.ToUInt16(bytes, 4) >= 8, $"{type.IconFile} has fewer than 8 sizes");
        }
    }

    [Fact]
    public void Registering_again_writes_nothing_and_reports_no_change()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Html, Exe);
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.False(FileAssociations.Register(registry, FileAssociations.Html, Exe));
        Assert.Equal(before, registry.Snapshot());
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, Exe));
    }

    [Fact]
    public void A_new_exe_path_rewrites_every_command_and_icon()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Markdown, @"C:\Old\current\Folio.exe");

        Assert.True(FileAssociations.Register(registry, FileAssociations.Markdown, Exe));

        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.DoesNotContain(registry.Snapshot(), line => line.Contains(@"C:\Old", StringComparison.Ordinal));
    }

    [Fact]
    public void Unregistering_on_a_hive_that_had_nothing_leaves_it_exactly_as_before()
    {
        InMemoryRegistry registry = EmptyHive();
        IReadOnlyList<string> before = registry.Snapshot();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true }, Exe);

        Assert.True(FileAssociations.UnregisterAll(registry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void Unregistering_removes_only_Folio_values_and_keeps_other_apps_data_byte_for_byte()
    {
        InMemoryRegistry registry = EmptyHive();
        // Another editor's association, Open with entries, verbs and unrelated data, as Windows and apps leave them.
        registry.Seed(@"Software\Classes\.md", null, RegistryData.String("VSCode.md"));
        registry.Seed(@"Software\Classes\.md", "Content Type", RegistryData.String("text/markdown"));
        registry.Seed(@"Software\Classes\.md\OpenWithProgids", "VSCode.md", RegistryData.Empty);
        registry.Seed(@"Software\Classes\.md\OpenWithProgids", "Typora.md", RegistryData.String(string.Empty));
        registry.Seed(@"Software\Classes\.html\OpenWithProgids", "ChromeHTML", RegistryData.Empty);
        registry.Seed(@"Software\Classes\SystemFileAssociations\.md\shell\edit\command", null, RegistryData.String("notepad.exe \"%1\""));
        registry.Seed(@"Software\Classes\SystemFileAssociations\image\shell\x", "Blob", new RegistryData(RegistryValueType.Other, string.Empty));
        registry.Seed(@"Software\Classes\VSCode.md\shell\open\command", null, RegistryData.String("\"C:\\Code.exe\" \"%1\""));
        registry.SeedKey(@"Software\Classes\.htm"); // an existing empty key: kept because Folio did not empty it
        IReadOnlyList<string> before = registry.Snapshot();

        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true }, Exe);
        Assert.NotEqual(before, registry.Snapshot());
        FileAssociations.UnregisterAll(registry);

        Assert.Equal(before.Where(l => l != @"Software\Classes\.htm"), registry.Snapshot().Where(l => l != @"Software\Classes\.htm"));
        // Documented limit (ADR 0720): an empty key Folio wrote into and emptied again is pruned, even if it pre-existed empty.
        Assert.False(registry.KeyExists(@"Software\Classes\.htm"));
    }

    [Fact]
    public void Apply_follows_the_toggles_one_type_at_a_time()
    {
        InMemoryRegistry registry = EmptyHive();

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Html"));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Html = true }, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.Null(registry.GetValue(@"Software\Classes\.md\OpenWithProgids", "Folio.Markdown"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, Exe));

        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings { Html = true }, Exe));
        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }

    [Fact]
    public void Unregistering_what_was_never_registered_reports_no_change()
    {
        InMemoryRegistry registry = EmptyHive();
        Assert.False(FileAssociations.UnregisterAll(registry));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }
}
