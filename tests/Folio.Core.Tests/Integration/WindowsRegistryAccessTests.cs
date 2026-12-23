using System.Runtime.Versioning;
using Folio.Core.Integration;
using Folio.Core.Settings;
using Microsoft.Win32;
using Xunit;

namespace Folio.Core.Tests.Integration;

/// <summary>
/// The real registry adapter, only ever below an isolated <c>HKCU\Software\Folio.Tests\&lt;guid&gt;</c> that each test creates
/// and deletes (ADR 0723). Nothing here touches Software\Classes, Environment, PATH or any real association, and nothing
/// broadcasts (the notifier is a recorder).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryAccessTests : IDisposable
{
    private readonly string _name = "t" + Guid.NewGuid().ToString("N");
    private readonly WindowsRegistryAccess _registry;

    public WindowsRegistryAccessTests()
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
    public void The_test_root_is_below_Software_Folio_Tests_and_names_cannot_escape_it()
    {
        Assert.Equal(@"Software\Folio.Tests\" + _name, _registry.BasePath);
        Assert.Throws<ArgumentException>(() => WindowsRegistryAccess.ForTests(@"..\Classes"));
        Assert.Throws<ArgumentException>(() => WindowsRegistryAccess.ForTests(".."));
        Assert.Throws<ArgumentException>(() => _registry.SetValue(@"a\..\..\x", "v", RegistryData.String("x")));
        Assert.Throws<ArgumentException>(() => _registry.SetValue(@"\Software", "v", RegistryData.String("x")));
        Assert.Throws<InvalidOperationException>(() => WindowsRegistryAccess.CurrentUser().DeleteTestRoot());
    }

    [Fact]
    public void Values_round_trip_with_their_type_and_unexpanded_text()
    {
        _registry.SetValue(@"Environment", "Path", RegistryData.ExpandString(@"%USERPROFILE%\bin;C:\A B"));
        _registry.SetValue(@"Environment", "Plain", RegistryData.String("%NOT_EXPANDED%"));
        _registry.SetValue(@"Software\Classes\.md\OpenWithProgids", "Folio.Markdown", RegistryData.Empty);
        _registry.SetValue(@"Software\Classes\Folio.Markdown", null, RegistryData.String("Markdown document"));

        Assert.Equal(RegistryData.ExpandString(@"%USERPROFILE%\bin;C:\A B"), _registry.GetValue("Environment", "Path"));
        Assert.Equal(RegistryData.String("%NOT_EXPANDED%"), _registry.GetValue("Environment", "plain"));
        Assert.Equal(RegistryData.Empty, _registry.GetValue(@"Software\Classes\.md\OpenWithProgids", "Folio.Markdown"));
        Assert.Equal(RegistryData.String("Markdown document"), _registry.GetValue(@"Software\Classes\Folio.Markdown", null));
        Assert.Null(_registry.GetValue("Environment", "Missing"));
        Assert.Null(_registry.GetValue("NoSuchKey", null));
        Assert.Null(_registry.GetValue(@"Software\Classes\.md", null)); // a key without a default value

        using RegistryKey raw = Registry.CurrentUser.OpenSubKey(_registry.BasePath + @"\Environment")!;
        Assert.Equal(RegistryValueKind.ExpandString, raw.GetValueKind("Path"));
        Assert.Equal(RegistryValueKind.None, Registry.CurrentUser.OpenSubKey(_registry.BasePath + @"\Software\Classes\.md\OpenWithProgids")!.GetValueKind("Folio.Markdown"));
    }

    [Fact]
    public void Values_of_other_types_are_reported_as_Other_and_cannot_be_written()
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(_registry.BasePath + @"\Environment"))
        {
            k.SetValue("Path", 42, RegistryValueKind.DWord);
        }

        Assert.Equal(RegistryValueType.Other, _registry.GetValue("Environment", "Path")!.Value.Type);
        Assert.Equal(UserPathChange.UnsupportedValueType, UserPath.Add(_registry, @"C:\x"));
        Assert.Throws<ArgumentException>(() => _registry.SetValue("Environment", "X", new RegistryData(RegistryValueType.Other, "")));
    }

    [Fact]
    public void Deleting_values_and_trees_and_testing_for_empty_keys()
    {
        _registry.SetValue(@"A\B\C", "v", RegistryData.String("1"));

        Assert.True(_registry.KeyExists(@"A\B"));
        Assert.False(_registry.IsKeyEmpty(@"A\B")); // has a subkey
        Assert.True(_registry.DeleteValue(@"A\B\C", "v"));
        Assert.False(_registry.DeleteValue(@"A\B\C", "v"));
        Assert.True(_registry.IsKeyEmpty(@"A\B\C"));
        Assert.True(_registry.DeleteKeyTree(@"A"));
        Assert.False(_registry.DeleteKeyTree(@"A"));
        Assert.False(_registry.KeyExists(@"A\B\C"));
        Assert.False(_registry.IsKeyEmpty(@"A")); // missing is not "empty"
    }

    [Fact]
    public void Defaults_toggles_update_and_uninstall_against_the_isolated_root_leave_it_exactly_as_before()
    {
        const string root = @"C:\Users\Ada Lovelace\AppData\Local\FolioApp";
        _registry.SetValue("Environment", "Path", RegistryData.ExpandString(@"%USERPROFILE%\.dotnet\tools;C:\Program Files\Git\cmd;"));
        _registry.SetValue(@"Software\Classes\.md\OpenWithProgids", "VSCode.md", RegistryData.Empty);
        _registry.SetValue(@"Software\Classes\.md", null, RegistryData.String("VSCode.md"));
        IReadOnlyList<string> before = Dump();
        var notifier = new RecordingNotifier();
        var integration = new ShellIntegration(_registry, notifier, root);

        integration.Apply(new FileAssociationSettings(), folioOnPath: false);
        Assert.Equal(before, Dump()); // the defaults change nothing (owner decision q15)
        integration.Apply(new FileAssociationSettings { Markdown = true, Html = true }, folioOnPath: true);
        Assert.True(FileAssociations.IsRegistered(_registry, FileAssociations.Markdown, integration.ExePath));
        Assert.True(FileAssociations.IsRegistered(_registry, FileAssociations.Html, integration.ExePath));
        Assert.Equal(
            RegistryData.ExpandString(@"%USERPROFILE%\.dotnet\tools;C:\Program Files\Git\cmd;" + root + @"\current\bin;"),
            _registry.GetValue("Environment", "Path"));
        Assert.Equal(RegistryData.String("VSCode.md"), _registry.GetValue(@"Software\Classes\.md", null));
        IReadOnlyList<string> installed = Dump();

        ShellIntegrationResult updated = integration.Apply(new FileAssociationSettings { Markdown = true, Html = true }, folioOnPath: true);
        Assert.False(updated.AssociationsChanged);
        Assert.Equal(installed, Dump());

        integration.Uninstall();
        Assert.Equal(before, Dump());
        Assert.Equal((2, 2), (notifier.Associations, notifier.Environment));
    }

    /// <summary>Every key and value below the test root, with raw kinds and unexpanded data.</summary>
    private List<string> Dump()
    {
        var lines = new List<string>();
        void Walk(RegistryKey key, string path)
        {
            lines.Add(path);
            foreach (string name in key.GetValueNames().Order(StringComparer.OrdinalIgnoreCase))
            {
                object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                string text = value is byte[] bytes ? Convert.ToHexString(bytes) : value?.ToString() ?? "";
                lines.Add($"{path} | {name} | {key.GetValueKind(name)} | {text}");
            }

            foreach (string sub in key.GetSubKeyNames().Order(StringComparer.OrdinalIgnoreCase))
            {
                using RegistryKey child = key.OpenSubKey(sub)!;
                Walk(child, path + "\\" + sub);
            }
        }

        using RegistryKey? rootKey = Registry.CurrentUser.OpenSubKey(_registry.BasePath);
        if (rootKey is not null)
        {
            Walk(rootKey, "");
        }

        return lines;
    }
}
