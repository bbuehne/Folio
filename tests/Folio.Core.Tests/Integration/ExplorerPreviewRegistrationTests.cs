using System.Runtime.Versioning;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Microsoft.Win32;
using Xunit;

namespace Folio.Core.Tests.Integration;

/// <summary>The per-user registration of the Explorer preview handler (folio-4x5.4, ADR 0736) against an in-memory registry.</summary>
public sealed class ExplorerPreviewRegistrationTests
{
    private const string Server = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp\current\Folio.PreviewHandler.exe";
    private const string Clsid = "{7AC1DBD7-76AA-48FB-9CFD-C90B0A6ED294}";
    private const string MdHandler = @"Software\Classes\.md\ShellEx\{8895B1C6-B41F-4C1C-A562-0D564250836F}";
    private const string MarkdownHandler = @"Software\Classes\.markdown\ShellEx\{8895B1C6-B41F-4C1C-A562-0D564250836F}";
    private const string OtherHandler = "{45C61D60-1D4B-4D3F-A1D2-ACDB4F6EC0F0}";

    /// <summary>A profile's hive as Windows creates it: these keys always exist.</summary>
    internal static InMemoryRegistry Hive(InMemoryRegistry? registry = null)
    {
        registry ??= new InMemoryRegistry();
        registry.SeedKey(FileAssociations.ClassesKey);
        registry.SeedKey(FileAssociations.ClassesKey + @"\CLSID");
        registry.SeedKey(@"Software\Microsoft\Windows\CurrentVersion");
        return registry;
    }

    [Fact]
    public void Registering_writes_a_local_server_class_and_the_handler_of_both_extensions()
    {
        InMemoryRegistry registry = Hive();

        ExplorerPreviewResult result = ExplorerPreviewRegistration.Register(registry, Server);

        Assert.True(result.Changed);
        Assert.Equal([".md", ".markdown"], result.Registered);
        Assert.Empty(result.Blocked);
        Assert.Equal(Clsid, ExplorerPreviewRegistration.ClsidText);
        string clsidKey = @"Software\Classes\CLSID\" + Clsid;
        Assert.Equal(RegistryData.String("Folio Markdown preview"), registry.GetValue(clsidKey, null));
        Assert.Equal(RegistryData.String("Folio Markdown preview"), registry.GetValue(clsidKey, "DisplayName"));
        Assert.Equal(RegistryData.String("\"" + Server + "\""), registry.GetValue(clsidKey + @"\LocalServer32", null));
        Assert.Equal(RegistryData.String(Clsid), registry.GetValue(MdHandler, null));
        Assert.Equal(RegistryData.String(Clsid), registry.GetValue(MarkdownHandler, null));
        Assert.Equal(RegistryData.String("Folio Markdown preview"), registry.GetValue(@"Software\Microsoft\Windows\CurrentVersion\PreviewHandlers", Clsid));

        // Never in-process, never a surrogate, never a machine-wide or default-app change.
        Assert.DoesNotContain(registry.Keys, k => k.Contains("InprocServer32", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registry.Keys, k => k.Contains("AppID", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registry.Keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        Assert.Null(registry.GetValue(@"Software\Classes\.md", null));
        Assert.Equal([".md", ".markdown"], ExplorerPreviewRegistration.RegisteredExtensions(registry, Server));
    }

    [Fact]
    public void Registering_again_writes_nothing()
    {
        InMemoryRegistry registry = Hive();
        ExplorerPreviewRegistration.Register(registry, Server);
        IReadOnlyList<string> once = registry.Snapshot();

        ExplorerPreviewResult again = ExplorerPreviewRegistration.Register(registry, Server);

        Assert.False(again.Changed);
        Assert.Equal(once, registry.Snapshot());
    }

    [Fact]
    public void A_moved_install_rewrites_the_server_path()
    {
        InMemoryRegistry registry = Hive();
        ExplorerPreviewRegistration.Register(registry, Server);
        const string moved = @"D:\Apps\FolioApp\current\Folio.PreviewHandler.exe";

        Assert.Empty(ExplorerPreviewRegistration.RegisteredExtensions(registry, moved));
        Assert.True(ExplorerPreviewRegistration.Register(registry, moved).Changed);
        Assert.Equal(RegistryData.String("\"" + moved + "\""), registry.GetValue(@"Software\Classes\CLSID\" + Clsid + @"\LocalServer32", null));
    }

    [Fact]
    public void Another_apps_per_user_handler_is_never_taken_over()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(MdHandler, null, RegistryData.String(OtherHandler));

        ExplorerPreviewResult result = ExplorerPreviewRegistration.Register(registry, Server);

        Assert.Equal([".markdown"], result.Registered);
        Assert.Equal([".md"], result.Blocked);
        Assert.Equal(RegistryData.String(OtherHandler), registry.GetValue(MdHandler, null));
        Assert.Equal(RegistryData.String(Clsid), registry.GetValue(MarkdownHandler, null));

        // Turning it off removes Folio's and leaves the other app's handler exactly as it was.
        Assert.True(ExplorerPreviewRegistration.Apply(registry, enabled: false, Server).Changed);
        Assert.Equal(RegistryData.String(OtherHandler), registry.GetValue(MdHandler, null));
        Assert.False(registry.KeyExists(@"Software\Classes\.markdown"));
    }

    [Fact]
    public void When_every_extension_belongs_to_another_handler_nothing_of_Folios_is_written()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(MdHandler, null, RegistryData.String(OtherHandler));
        registry.Seed(MarkdownHandler, null, RegistryData.String(OtherHandler));
        IReadOnlyList<string> before = registry.Snapshot();

        ExplorerPreviewResult result = ExplorerPreviewRegistration.Register(registry, Server);

        Assert.False(result.Changed);
        Assert.Empty(result.Registered);
        Assert.Equal([".md", ".markdown"], result.Blocked);
        Assert.Equal(before, registry.Snapshot());
    }

    [Fact]
    public void Folios_value_in_another_spelling_is_recognised_as_its_own()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(MdHandler, null, RegistryData.String(" " + Clsid.ToLowerInvariant() + " "));

        ExplorerPreviewResult result = ExplorerPreviewRegistration.Register(registry, Server);

        Assert.Equal([".md", ".markdown"], result.Registered);
        Assert.Equal(RegistryData.String(Clsid), registry.GetValue(MdHandler, null));
    }

    [Fact]
    public void Unregistering_restores_the_hive_and_keeps_other_values_under_the_extension()
    {
        InMemoryRegistry registry = Hive();
        registry.Seed(@"Software\Classes\.md\OpenWithProgids", "VSCode.md", RegistryData.Empty);
        registry.Seed(@"Software\Classes\.md\ShellEx\{BB2E617C-0920-11d1-9A0B-00C04FC2D6C1}", null, RegistryData.String("{thumbnail}"));
        registry.Seed(@"Software\Microsoft\Windows\CurrentVersion\PreviewHandlers", OtherHandler, RegistryData.String("Someone else's"));
        IReadOnlyList<string> before = registry.Snapshot();
        ExplorerPreviewRegistration.Register(registry, Server);

        Assert.True(ExplorerPreviewRegistration.Unregister(registry));

        Assert.Equal(before, registry.Snapshot());
        Assert.False(registry.KeyExists(@"Software\Classes\.markdown"));
        Assert.True(registry.KeyExists(FileAssociations.ClassesKey));
        Assert.False(ExplorerPreviewRegistration.Unregister(registry));
    }

    [Fact]
    public void A_server_path_with_a_quote_is_refused()
    {
        Assert.Throws<ArgumentException>(() => ExplorerPreviewRegistration.Register(Hive(), "C:\\a\"b\\x.exe"));
        Assert.Throws<ArgumentException>(() => ExplorerPreviewRegistration.Register(Hive(), ""));
    }
}

/// <summary>The same registration through the real registry adapter, below an isolated test root (ADR 0723).</summary>
[SupportedOSPlatform("windows")]
public sealed class ExplorerPreviewRegistrationRegistryTests : IDisposable
{
    private readonly string _name = "t" + Guid.NewGuid().ToString("N");
    private readonly WindowsRegistryAccess _registry;

    public ExplorerPreviewRegistrationRegistryTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows registry.");
        _registry = WindowsRegistryAccess.ForTests(_name);
    }

    public void Dispose()
    {
        _registry.DeleteTestRoot();
        using RegistryKey? left = Registry.CurrentUser.OpenSubKey(WindowsRegistryAccess.TestRootKey + "\\" + _name);
        Assert.Null(left);
    }

    [Fact]
    public void Register_and_unregister_round_trip_in_a_real_hive()
    {
        const string server = @"C:\Folio Test\current\Folio.PreviewHandler.exe";
        _registry.SetValue(@"Software\Classes\.md\OpenWithProgids", "Other.md", RegistryData.Empty);

        Assert.True(ExplorerPreviewRegistration.Register(_registry, server).Changed);
        Assert.Equal([".md", ".markdown"], ExplorerPreviewRegistration.RegisteredExtensions(_registry, server));
        using (RegistryKey? local = Registry.CurrentUser.OpenSubKey(_registry.BasePath + @"\Software\Classes\CLSID\" + ExplorerPreviewRegistration.ClsidText + @"\LocalServer32"))
        {
            Assert.Equal("\"" + server + "\"", local?.GetValue(null));
            Assert.Equal(RegistryValueKind.String, local!.GetValueKind(null));
        }

        Assert.True(ExplorerPreviewRegistration.Unregister(_registry));
        Assert.Empty(ExplorerPreviewRegistration.RegisteredExtensions(_registry, server));
        Assert.False(_registry.KeyExists(ExplorerPreviewRegistration.ClsidKey));
        Assert.False(_registry.KeyExists(@"Software\Classes\.markdown"));
        Assert.False(_registry.KeyExists(@"Software\Classes\.md\ShellEx"));
        Assert.Equal(RegistryData.Empty, _registry.GetValue(@"Software\Classes\.md\OpenWithProgids", "Other.md"));
    }
}
