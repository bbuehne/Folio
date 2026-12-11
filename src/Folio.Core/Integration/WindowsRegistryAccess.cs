using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Folio.Core.Integration;

/// <summary>
/// <see cref="IRegistryAccess"/> over the real Windows registry, below a fixed base key of <c>HKEY_CURRENT_USER</c>
/// (ADR 0723). Never HKLM: Folio installs per user without administrator rights.
/// <para>
/// <see cref="CurrentUser"/> (base: the hive itself) is used only by the installed app's hooks and the settings follower.
/// Tests use <see cref="ForTests"/>, whose base is <c>HKCU\Software\Folio.Tests\&lt;name&gt;</c>; the constructor refuses
/// any other base, so a test cannot reach <c>Software\Classes</c>, <c>Environment</c> or anything else that is real.
/// </para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryAccess : IRegistryAccess
{
    /// <summary>The only place below HKCU that tests may use.</summary>
    public const string TestRootKey = @"Software\Folio.Tests";

    private readonly string _base;

    private WindowsRegistryAccess(string basePath)
    {
        _base = basePath;
    }

    /// <summary>The real <c>HKEY_CURRENT_USER</c>. For the installed app only; never in tests.</summary>
    public static WindowsRegistryAccess CurrentUser() => new(string.Empty);

    /// <summary>An isolated root <c>HKCU\Software\Folio.Tests\&lt;name&gt;</c>. The caller deletes it with <see cref="DeleteTestRoot"/>.</summary>
    public static WindowsRegistryAccess ForTests(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Contains('\\', StringComparison.Ordinal) || name.Contains('/', StringComparison.Ordinal) || name is "." or "..")
        {
            throw new ArgumentException("A test root name is a single key name.", nameof(name));
        }

        return new WindowsRegistryAccess(TestRootKey + "\\" + name);
    }

    /// <summary>The full path below HKCU this instance writes under (empty for <see cref="CurrentUser"/>).</summary>
    public string BasePath => _base;

    /// <summary>Deletes this test root and everything in it. Refuses on <see cref="CurrentUser"/>.</summary>
    public void DeleteTestRoot()
    {
        if (!_base.StartsWith(TestRootKey + "\\", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only a test root can be deleted as a whole.");
        }

        Registry.CurrentUser.DeleteSubKeyTree(_base, throwOnMissingSubKey: false);
        using RegistryKey? parent = Registry.CurrentUser.OpenSubKey(TestRootKey, writable: true);
        if (parent is not null && parent.SubKeyCount == 0 && parent.ValueCount == 0)
        {
            Registry.CurrentUser.DeleteSubKey(TestRootKey, throwOnMissingSubKey: false);
        }
    }

    public RegistryData? GetValue(string key, string? name)
    {
        using RegistryKey? k = Open(key, writable: false);
        if (k is null)
        {
            return null;
        }

        string valueName = name ?? string.Empty;
        object? raw = k.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw is null && !k.GetValueNames().Contains(valueName, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        return k.GetValueKind(valueName) switch
        {
            RegistryValueKind.String => RegistryData.String(raw as string ?? string.Empty),
            RegistryValueKind.ExpandString => RegistryData.ExpandString(raw as string ?? string.Empty),
            RegistryValueKind.None => raw is byte[] { Length: > 0 } ? new RegistryData(RegistryValueType.Other, string.Empty) : RegistryData.Empty,
            _ => new RegistryData(RegistryValueType.Other, string.Empty),
        };
    }

    public void SetValue(string key, string? name, RegistryData data)
    {
        using RegistryKey k = Registry.CurrentUser.CreateSubKey(Full(key), writable: true);
        switch (data.Type)
        {
            case RegistryValueType.String:
                k.SetValue(name ?? string.Empty, data.Text, RegistryValueKind.String);
                break;
            case RegistryValueType.ExpandString:
                k.SetValue(name ?? string.Empty, data.Text, RegistryValueKind.ExpandString);
                break;
            case RegistryValueType.None:
                k.SetValue(name ?? string.Empty, Array.Empty<byte>(), RegistryValueKind.None);
                break;
            default:
                throw new ArgumentException("Folio never writes values of other types.", nameof(data));
        }
    }

    public bool DeleteValue(string key, string? name)
    {
        using RegistryKey? k = Open(key, writable: true);
        string valueName = name ?? string.Empty;
        if (k is null || !k.GetValueNames().Contains(valueName, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        k.DeleteValue(valueName, throwOnMissingValue: false);
        return true;
    }

    public bool KeyExists(string key)
    {
        using RegistryKey? k = Open(key, writable: false);
        return k is not null;
    }

    public bool IsKeyEmpty(string key)
    {
        using RegistryKey? k = Open(key, writable: false);
        return k is not null && k.SubKeyCount == 0 && k.ValueCount == 0;
    }

    public bool DeleteKeyTree(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (!KeyExists(key))
        {
            return false;
        }

        Registry.CurrentUser.DeleteSubKeyTree(Full(key), throwOnMissingSubKey: false);
        return true;
    }

    private RegistryKey? Open(string key, bool writable) => Registry.CurrentUser.OpenSubKey(Full(key), writable);

    private string Full(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length == 0)
        {
            return _base;
        }

        if (key.StartsWith('\\') || key.Split('\\').Any(part => part.Length == 0 || part is "." or ".."))
        {
            throw new ArgumentException($"Invalid relative key path '{key}'.", nameof(key));
        }

        return _base.Length == 0 ? key : _base + "\\" + key;
    }
}
