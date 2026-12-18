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
        registry.Seed(@"Software\RegisteredApplications", "Brave", RegistryData.String(@"Software\Clients\StartMenuInternet\Brave\Capabilities"));
        registry.Seed(@"Software\Clients\StartMenuInternet\Brave\Capabilities\FileAssociations", ".html", RegistryData.String("BraveHTML"));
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

    [Fact]
    public void Registering_a_type_registers_Folio_as_a_capable_application_for_its_extensions()
    {
        InMemoryRegistry registry = EmptyHive();

        FileAssociations.Register(registry, FileAssociations.Markdown, Exe);

        // Default Programs layout (ADR 0735): RegisteredApplications\Folio points at the capabilities, a path from the hive root.
        Assert.Equal(RegistryData.String(@"Software\Folio\Capabilities"), registry.GetValue(@"Software\RegisteredApplications", "Folio"));
        Assert.Equal(RegistryData.String("Folio"), registry.GetValue(@"Software\Folio\Capabilities", "ApplicationName"));
        Assert.Equal(RegistryData.String(FileAssociations.ApplicationDescription), registry.GetValue(@"Software\Folio\Capabilities", "ApplicationDescription"));
        Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(@"Software\Folio\Capabilities", "ApplicationIcon"));
        Assert.Equal(RegistryData.String("Folio.Markdown"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".md"));
        Assert.Equal(RegistryData.String("Folio.Markdown"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".markdown"));
        Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".html"));

        // Still never the default: no UserChoice, no extension default value.
        Assert.DoesNotContain(registry.Keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase) || k.Contains("FileExts", StringComparison.OrdinalIgnoreCase));
        Assert.Null(registry.GetValue(@"Software\Classes\.md", null));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
    }

    [Fact]
    public void The_capable_application_stays_while_any_type_is_registered_and_goes_with_the_last()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true }, Exe);
        Assert.Equal(RegistryData.String("Folio.Html"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".htm"));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Html = true }, Exe));
        Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".md"));
        Assert.NotNull(registry.GetValue(@"Software\RegisteredApplications", "Folio"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, Exe));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.False(registry.KeyExists(@"Software\Folio"));
        Assert.False(registry.KeyExists(@"Software\RegisteredApplications"));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }

    [Fact]
    public void Switching_from_one_type_to_the_other_never_removes_the_capable_application()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe);
        var tracking = new DeletionTracker(registry);

        FileAssociations.Apply(tracking, new FileAssociationSettings { Html = true }, Exe);

        Assert.DoesNotContain(tracking.Deleted, d => d.StartsWith(@"Software\RegisteredApplications", StringComparison.OrdinalIgnoreCase) || d.Equals(@"Software\Folio\Capabilities", StringComparison.OrdinalIgnoreCase));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, Exe));
    }

    [Fact]
    public void A_registration_from_before_the_capabilities_is_not_current_and_registering_adds_them()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Markdown, Exe);
        registry.DeleteKeyTree(@"Software\Folio");
        registry.DeleteKeyTree(@"Software\RegisteredApplications"); // as an install from before ADR 0735 left it

        Assert.False(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.Equal(RegistryData.String(@"Software\Folio\Capabilities"), registry.GetValue(@"Software\RegisteredApplications", "Folio"));
    }

    [Fact]
    public void Unregistering_keeps_a_RegisteredApplications_value_named_Folio_that_points_elsewhere()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Markdown, Exe);
        registry.SetValue(@"Software\RegisteredApplications", "Folio", RegistryData.String(@"Software\SomeoneElse\Folio\Capabilities"));

        FileAssociations.UnregisterAll(registry);

        Assert.Equal(RegistryData.String(@"Software\SomeoneElse\Folio\Capabilities"), registry.GetValue(@"Software\RegisteredApplications", "Folio"));
        Assert.False(registry.KeyExists(@"Software\Folio\Capabilities"));
    }

    // ---- LaTeX (ADR 0828: the .tex toggle ADR 0200 removed, back with ADR 0201) ----

    [Fact]
    public void Registering_LaTeX_writes_the_ProgID_OpenWithProgids_verb_and_capability_for_tex_only()
    {
        InMemoryRegistry registry = EmptyHive();

        Assert.True(FileAssociations.Register(registry, FileAssociations.Latex, Exe));

        Assert.Equal("Folio.Latex", FileAssociations.Latex.ProgId);
        Assert.Equal([".tex"], FileAssociations.Latex.Extensions);
        Assert.Equal(RegistryData.String("LaTeX document"), registry.GetValue(@"Software\Classes\Folio.Latex", null));
        Assert.Equal(RegistryData.String("LaTeX document"), registry.GetValue(@"Software\Classes\Folio.Latex", "FriendlyTypeName"));
        Assert.Equal(
            RegistryData.String(@"""C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\Assets\Latex.ico"",0"),
            registry.GetValue(@"Software\Classes\Folio.Latex\DefaultIcon", null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(@"Software\Classes\Folio.Latex\shell\open\command", null));
        Assert.Equal(RegistryData.Empty, registry.GetValue(@"Software\Classes\.tex\OpenWithProgids", "Folio.Latex"));
        const string verb = @"Software\Classes\SystemFileAssociations\.tex\shell\Folio.Open";
        Assert.Equal(RegistryData.String("Open with Folio"), registry.GetValue(verb, null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(verb, "Icon"));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(verb + @"\command", null));
        Assert.Equal(RegistryData.String("Folio.Latex"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".tex"));
        Assert.Equal(RegistryData.String(@"Software\Folio\Capabilities"), registry.GetValue(@"Software\RegisteredApplications", "Folio"));

        // Never the default (ADR 0720): no value on .tex itself, no UserChoice; the other types are untouched.
        Assert.Null(registry.GetValue(@"Software\Classes\.tex", null));
        Assert.DoesNotContain(registry.Keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Html"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Latex, Exe));
        Assert.False(FileAssociations.Register(registry, FileAssociations.Latex, Exe));
    }

    [Fact]
    public void The_LaTeX_toggle_on_and_off_restores_the_hive_snapshot_exactly()
    {
        InMemoryRegistry registry = EmptyHive();
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Latex = true }, Exe));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Latex, Exe));
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings { Latex = true }, Exe));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.Equal(before, registry.Snapshot());
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
    }

    [Fact]
    public void LaTeX_follows_its_own_toggle_and_the_capable_application_goes_with_the_last_type()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true, Latex = true }, Exe);

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true }, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Latex"));
        Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".tex"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Html, Exe));

        FileAssociations.Apply(registry, new FileAssociationSettings { Latex = true }, Exe);
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.NotNull(registry.GetValue(@"Software\RegisteredApplications", "Folio"));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.False(registry.KeyExists(@"Software\Folio"));
        Assert.False(registry.KeyExists(@"Software\RegisteredApplications"));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }

    [Fact]
    public void Switching_to_LaTeX_alone_never_removes_the_capable_application()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe);
        var tracking = new DeletionTracker(registry);

        FileAssociations.Apply(tracking, new FileAssociationSettings { Latex = true }, Exe);

        Assert.DoesNotContain(tracking.Deleted, d => d.StartsWith(@"Software\RegisteredApplications", StringComparison.OrdinalIgnoreCase) || d.Equals(@"Software\Folio\Capabilities", StringComparison.OrdinalIgnoreCase));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Latex, Exe));
    }

    [Fact]
    public void Uninstalling_removes_LaTeX_and_keeps_other_apps_tex_keys_byte_for_byte()
    {
        InMemoryRegistry registry = EmptyHive();
        // What TeXworks, VS Code or Windows leave per user for .tex.
        registry.Seed(@"Software\Classes\.tex", null, RegistryData.String("TeXworks.tex"));
        registry.Seed(@"Software\Classes\.tex", "Content Type", RegistryData.String("application/x-tex"));
        registry.Seed(@"Software\Classes\.tex\OpenWithProgids", "TeXworks.tex", RegistryData.Empty);
        registry.Seed(@"Software\Classes\.tex\OpenWithProgids", "VSCode.tex", RegistryData.String(string.Empty));
        registry.Seed(@"Software\Classes\SystemFileAssociations\.tex\shell\edit\command", null, RegistryData.String("notepad.exe \"%1\""));
        registry.Seed(@"Software\Classes\TeXworks.tex\shell\open\command", null, RegistryData.String("\"C:\\TeXworks.exe\" \"%1\""));
        IReadOnlyList<string> before = registry.Snapshot();

        FileAssociations.Apply(registry, new FileAssociationSettings { Latex = true }, Exe);
        Assert.NotEqual(before, registry.Snapshot());
        Assert.True(FileAssociations.UnregisterAll(registry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void Unregistering_LaTeX_keeps_a_tex_capability_that_names_another_ProgID()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Latex, Exe);
        registry.SetValue(@"Software\Folio\Capabilities\FileAssociations", ".tex", RegistryData.String("Other.tex"));

        FileAssociations.Unregister(registry, FileAssociations.Latex);

        Assert.Equal(RegistryData.String("Other.tex"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".tex"));
    }

    // ---- Text and config files (ADR 0839) ----

    private static readonly string[] TextExtensions = [".txt", ".log", ".json", ".yaml", ".yml", ".toml", ".ini", ".xml"];

    /// <summary>Scripts and other files Windows runs or handles specially, plus secrets: never registered (ADR 0839 decision 3).</summary>
    private static readonly string[] NeverRegistered = [".bat", ".cmd", ".ps1", ".vbs", ".js", ".reg", ".rtf", ".url", ".svg", ".env"];

    [Fact]
    public void Registering_Text_writes_the_ProgID_OpenWithProgids_verb_and_capability_for_every_text_extension()
    {
        InMemoryRegistry registry = EmptyHive();

        Assert.True(FileAssociations.Register(registry, FileAssociations.Text, Exe));

        Assert.Equal("Folio.Text", FileAssociations.Text.ProgId);
        Assert.Equal(TextExtensions, FileAssociations.Text.Extensions);
        Assert.Equal("Text.ico", FileAssociations.Text.IconFile);
        Assert.Equal(RegistryData.String("Text document"), registry.GetValue(@"Software\Classes\Folio.Text", null));
        Assert.Equal(RegistryData.String("Text document"), registry.GetValue(@"Software\Classes\Folio.Text", "FriendlyTypeName"));
        Assert.Equal(
            RegistryData.String(@"""C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\Assets\Text.ico"",0"),
            registry.GetValue(@"Software\Classes\Folio.Text\DefaultIcon", null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(@"Software\Classes\Folio.Text\shell\open\command", null));
        foreach (string ext in TextExtensions)
        {
            Assert.Equal(RegistryData.Empty, registry.GetValue($@"Software\Classes\{ext}\OpenWithProgids", "Folio.Text"));
            string verb = $@"Software\Classes\SystemFileAssociations\{ext}\shell\Folio.Open";
            Assert.Equal(RegistryData.String("Open with Folio"), registry.GetValue(verb, null));
            Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(verb, "Icon"));
            Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(verb + @"\command", null));
            Assert.Equal(RegistryData.String("Folio.Text"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ext));
            // Never the default (ADR 0720): no value on the extension itself.
            Assert.Null(registry.GetValue($@"Software\Classes\{ext}", null));
        }

        Assert.Equal(RegistryData.String(@"Software\Folio\Capabilities"), registry.GetValue(@"Software\RegisteredApplications", "Folio"));
        Assert.DoesNotContain(registry.Keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Text, Exe));
        Assert.False(FileAssociations.Register(registry, FileAssociations.Text, Exe));
    }

    [Fact]
    public void The_Text_toggle_on_and_off_restores_a_hive_that_holds_other_apps_text_keys_exactly()
    {
        InMemoryRegistry registry = EmptyHive();
        // What Notepad++, VS Code and Windows leave per user for these extensions.
        registry.Seed(@"Software\Classes\.txt", null, RegistryData.String("txtfile"));
        registry.Seed(@"Software\Classes\.txt", "Content Type", RegistryData.String("text/plain"));
        registry.Seed(@"Software\Classes\.txt\OpenWithProgids", "txtfile", RegistryData.Empty);
        registry.Seed(@"Software\Classes\.json\OpenWithProgids", "VSCode.json", RegistryData.String(string.Empty));
        registry.Seed(@"Software\Classes\.yaml\OpenWithProgids", "Notepad++_file", RegistryData.Empty);
        registry.Seed(@"Software\Classes\SystemFileAssociations\.xml\shell\edit\command", null, RegistryData.String("notepad.exe \"%1\""));
        registry.Seed(@"Software\Classes\SystemFileAssociations\.log\shell\Folio.Open2\command", null, RegistryData.String("\"C:\\Other.exe\" \"%1\""));
        registry.Seed(@"Software\Classes\VSCode.json\shell\open\command", null, RegistryData.String("\"C:\\Code.exe\" \"%1\""));
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Text = true }, Exe));
        Assert.NotEqual(before, registry.Snapshot());
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Text, Exe));
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings { Text = true }, Exe));
        // The other apps' values are still there while Folio is registered.
        Assert.Equal(RegistryData.String("txtfile"), registry.GetValue(@"Software\Classes\.txt", null));
        Assert.Equal(RegistryData.Empty, registry.GetValue(@"Software\Classes\.txt\OpenWithProgids", "txtfile"));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.Equal(before, registry.Snapshot());
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
    }

    [Fact]
    public void Text_follows_its_own_toggle_and_the_capable_application_goes_with_the_last_type()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Text = true }, Exe);

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Text"));
        Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".txt"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));

        FileAssociations.Apply(registry, new FileAssociationSettings { Text = true }, Exe);
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.NotNull(registry.GetValue(@"Software\RegisteredApplications", "Folio"));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }

    [Fact]
    public void Uninstalling_removes_Text_and_keeps_other_apps_text_keys_byte_for_byte()
    {
        InMemoryRegistry registry = EmptyHive();
        registry.Seed(@"Software\Classes\.json", null, RegistryData.String("VSCode.json"));
        registry.Seed(@"Software\Classes\.json\OpenWithProgids", "VSCode.json", RegistryData.Empty);
        registry.Seed(@"Software\Classes\.log\OpenWithProgids", "txtfile", RegistryData.Empty);
        registry.Seed(@"Software\Classes\SystemFileAssociations\.ini\shell\edit\command", null, RegistryData.String("notepad.exe \"%1\""));
        IReadOnlyList<string> before = registry.Snapshot();

        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true, Latex = true, Text = true }, Exe);
        Assert.NotEqual(before, registry.Snapshot());
        Assert.True(FileAssociations.UnregisterAll(registry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void Unregistering_Text_keeps_a_capability_that_names_another_ProgID()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Register(registry, FileAssociations.Text, Exe);
        registry.SetValue(@"Software\Folio\Capabilities\FileAssociations", ".json", RegistryData.String("Other.json"));

        FileAssociations.Unregister(registry, FileAssociations.Text);

        Assert.Equal(RegistryData.String("Other.json"), registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".json"));
        Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ".txt"));
    }

    [Fact]
    public void Scripts_rich_text_shortcuts_vector_images_and_secrets_are_in_no_registration()
    {
        InMemoryRegistry registry = EmptyHive();

        // Every toggle on, folders too: the widest registration Folio can make.
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true, Latex = true, Text = true, Folders = true }, Exe);

        string[] registered = [.. FileAssociations.All.SelectMany(t => t.Extensions)];
        foreach (string ext in NeverRegistered)
        {
            Assert.DoesNotContain(ext, registered, StringComparer.OrdinalIgnoreCase);
            Assert.False(registry.KeyExists($@"Software\Classes\{ext}"), ext);
            Assert.False(registry.KeyExists($@"Software\Classes\SystemFileAssociations\{ext}"), ext);
            Assert.Null(registry.GetValue(@"Software\Folio\Capabilities\FileAssociations", ext));
        }

        // No key anywhere in the written hive names one of them as an extension key.
        Assert.DoesNotContain(registry.Keys, k => NeverRegistered.Any(ext => k.Contains(@"\" + ext + @"\", StringComparison.OrdinalIgnoreCase) || k.EndsWith(@"\" + ext, StringComparison.OrdinalIgnoreCase)));
    }

    // ---- folders (ADR 0737) ----

    [Fact]
    public void Registering_folders_writes_the_folder_and_folder_background_verbs_and_nothing_else()
    {
        InMemoryRegistry registry = EmptyHive();

        Assert.True(FileAssociations.RegisterFolders(registry, Exe));

        const string item = @"Software\Classes\Directory\shell\Folio.Open";
        const string background = @"Software\Classes\Directory\Background\shell\Folio.Open";
        Assert.Equal(RegistryData.String("Open with Folio"), registry.GetValue(item, null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(item, "Icon"));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%1\""), registry.GetValue(item + @"\command", null));
        Assert.Equal(RegistryData.String("Open with Folio"), registry.GetValue(background, null));
        Assert.Equal(RegistryData.String("\"" + Exe + "\",0"), registry.GetValue(background, "Icon"));
        Assert.Equal(RegistryData.String("\"" + Exe + "\" \"%V\""), registry.GetValue(background + @"\command", null));

        // Not a file type: no ProgID, no Default apps capability, no default verb on Directory\shell, nothing outside Classes.
        Assert.Null(registry.GetValue(@"Software\Classes\Directory\shell", null));
        Assert.False(registry.KeyExists(@"Software\Folio"));
        Assert.False(registry.KeyExists(@"Software\RegisteredApplications"));
        Assert.All(registry.Keys.Where(k => k != "Software"), k => Assert.StartsWith(Classes, k, StringComparison.Ordinal));
        Assert.True(FileAssociations.AreFoldersRegistered(registry, Exe));
        Assert.False(FileAssociations.RegisterFolders(registry, Exe));
    }

    [Fact]
    public void Folder_verbs_follow_the_toggle_on_their_own_and_removing_them_restores_the_hive_exactly()
    {
        InMemoryRegistry registry = EmptyHive();
        IReadOnlyList<string> before = registry.Snapshot();

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Folders = true }, Exe));
        Assert.True(FileAssociations.AreFoldersRegistered(registry, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Markdown"));
        Assert.False(registry.KeyExists(@"Software\Classes\Folio.Html"));
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings { Folders = true }, Exe));

        // Turning file types on and off leaves the folder verbs alone, and the other way round.
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Folders = true }, Exe);
        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true }, Exe));
        Assert.False(registry.KeyExists(@"Software\Classes\Directory"));
        Assert.True(FileAssociations.IsRegistered(registry, FileAssociations.Markdown, Exe));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
        Assert.Equal(before, registry.Snapshot());
        Assert.False(FileAssociations.Apply(registry, new FileAssociationSettings(), Exe));
    }

    [Fact]
    public void Removing_the_folder_verbs_keeps_other_apps_folder_verbs_and_the_default_verb_byte_for_byte()
    {
        InMemoryRegistry registry = EmptyHive();
        // What other apps leave per user: their own verbs, a default verb, shell extensions, a value on Directory itself.
        registry.Seed(@"Software\Classes\Directory\shell", null, RegistryData.String("none"));
        registry.Seed(@"Software\Classes\Directory\shell\VSCode", null, RegistryData.String("Open with Code"));
        registry.Seed(@"Software\Classes\Directory\shell\VSCode\command", null, RegistryData.String("\"C:\\Code.exe\" \"%V\""));
        registry.Seed(@"Software\Classes\Directory\Background\shell\git_shell\command", null, RegistryData.String("git-bash.exe"));
        registry.Seed(@"Software\Classes\Directory\shellex\ContextMenuHandlers\X", null, RegistryData.String("{00000000-0000-0000-0000-000000000001}"));
        registry.Seed(@"Software\Classes\Directory", "AlwaysShowExt", RegistryData.String(string.Empty));
        registry.Seed(@"Software\Classes\Drive\shell\Other\command", null, RegistryData.String("other.exe"));
        IReadOnlyList<string> before = registry.Snapshot();

        FileAssociations.Apply(registry, new FileAssociationSettings { Folders = true }, Exe);
        Assert.Equal(RegistryData.String("none"), registry.GetValue(@"Software\Classes\Directory\shell", null)); // not clobbered
        Assert.True(FileAssociations.UnregisterFolders(registry));

        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void A_folder_verb_written_by_an_older_or_moved_Folio_is_rewritten_and_removing_takes_Folios_key_whatever_it_holds()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.RegisterFolders(registry, @"C:\Old\current\Folio.exe");
        Assert.False(FileAssociations.AreFoldersRegistered(registry, Exe));

        Assert.True(FileAssociations.Apply(registry, new FileAssociationSettings { Folders = true }, Exe));
        Assert.True(FileAssociations.AreFoldersRegistered(registry, Exe));
        Assert.DoesNotContain(registry.Snapshot(), line => line.Contains(@"C:\Old", StringComparison.Ordinal));

        // Folio.Open is Folio's key name (ADR 0720): an extra value under it goes with it, as for the file verb.
        registry.SetValue(@"Software\Classes\Directory\shell\Folio.Open", "Extended", RegistryData.String(string.Empty));
        Assert.True(FileAssociations.UnregisterAll(registry));
        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
    }

    [Fact]
    public void Uninstalling_removes_the_folder_verbs_with_the_file_types()
    {
        InMemoryRegistry registry = EmptyHive();
        FileAssociations.Apply(registry, new FileAssociationSettings { Markdown = true, Html = true, Folders = true }, Exe);

        Assert.True(FileAssociations.UnregisterAll(registry));

        Assert.Equal(EmptyHive().Snapshot(), registry.Snapshot());
        Assert.False(FileAssociations.UnregisterFolders(registry));
    }

    /// <summary>Passes everything through and records which keys and values were deleted.</summary>
    private sealed class DeletionTracker(IRegistryAccess inner) : IRegistryAccess
    {
        public List<string> Deleted { get; } = [];

        public RegistryData? GetValue(string key, string? name) => inner.GetValue(key, name);

        public void SetValue(string key, string? name, RegistryData data) => inner.SetValue(key, name, data);

        public bool DeleteValue(string key, string? name)
        {
            bool deleted = inner.DeleteValue(key, name);
            if (deleted)
            {
                Deleted.Add(key + " | " + name);
            }

            return deleted;
        }

        public bool KeyExists(string key) => inner.KeyExists(key);

        public bool IsKeyEmpty(string key) => inner.IsKeyEmpty(key);

        public bool DeleteKeyTree(string key)
        {
            bool deleted = inner.DeleteKeyTree(key);
            if (deleted)
            {
                Deleted.Add(key);
            }

            return deleted;
        }
    }
}
