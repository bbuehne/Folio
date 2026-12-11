namespace Folio.Core.Integration;

/// <summary>The registry value types Folio reads and writes. Anything else is <see cref="Other"/> and never rewritten.</summary>
public enum RegistryValueType
{
    /// <summary>REG_SZ.</summary>
    String,

    /// <summary>REG_EXPAND_SZ (the usual type of the user's <c>Path</c>).</summary>
    ExpandString,

    /// <summary>REG_NONE with no data (how <c>OpenWithProgids</c> entries are written).</summary>
    None,

    /// <summary>Any other type (binary, DWORD, multi-string...). Read only so Folio can refuse to touch it.</summary>
    Other,
}

/// <summary>A registry value as Folio sees it. <see cref="Text"/> is the raw, unexpanded text (empty for None and Other).</summary>
public readonly record struct RegistryData(RegistryValueType Type, string Text)
{
    public static RegistryData String(string text) => new(RegistryValueType.String, text);

    public static RegistryData ExpandString(string text) => new(RegistryValueType.ExpandString, text);

    public static RegistryData Empty { get; } = new(RegistryValueType.None, string.Empty);
}

/// <summary>
/// The registry seam (ADR 0723). Every key path is relative to a root chosen by whoever creates the instance: the real
/// <c>HKEY_CURRENT_USER</c> only in the installed app (<see cref="WindowsRegistryAccess.CurrentUser"/>), an isolated
/// <c>HKCU\Software\Folio.Tests\&lt;guid&gt;</c> or an in-memory fake in tests. Key paths use backslashes; a null or empty
/// value name is the key's default value. Values are read and written raw: environment references are never expanded.
/// </summary>
public interface IRegistryAccess
{
    /// <summary>The value, or null when the key or the value does not exist.</summary>
    RegistryData? GetValue(string key, string? name);

    /// <summary>Creates the key (and its parents) if needed and writes the value. <see cref="RegistryValueType.Other"/> is refused.</summary>
    void SetValue(string key, string? name, RegistryData data);

    /// <summary>Deletes one value. False when it did not exist.</summary>
    bool DeleteValue(string key, string? name);

    /// <summary>True when the key exists.</summary>
    bool KeyExists(string key);

    /// <summary>True when the key exists and has no values (not even a default value) and no subkeys.</summary>
    bool IsKeyEmpty(string key);

    /// <summary>Deletes the key with everything below it. False when it did not exist.</summary>
    bool DeleteKeyTree(string key);
}
