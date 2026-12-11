using Folio.Core.Integration;

namespace Folio.Core.Tests.Integration;

/// <summary>
/// An in-memory registry (ADR 0723): keys are case-insensitive paths, values case-insensitive names. Implements the same
/// contract as <see cref="WindowsRegistryAccess"/>, which <see cref="WindowsRegistryAccessTests"/> checks against an
/// isolated HKCU test root.
/// </summary>
internal sealed class InMemoryRegistry : IRegistryAccess
{
    private readonly SortedDictionary<string, SortedDictionary<string, RegistryData>> _keys = new(StringComparer.OrdinalIgnoreCase);

    public RegistryData? GetValue(string key, string? name) =>
        _keys.TryGetValue(key, out var values) && values.TryGetValue(name ?? string.Empty, out RegistryData data) ? data : null;

    public void SetValue(string key, string? name, RegistryData data)
    {
        if (data.Type == RegistryValueType.Other)
        {
            throw new ArgumentException("Folio never writes values of other types.", nameof(data));
        }

        Create(key)[name ?? string.Empty] = data;
    }

    /// <summary>Seeds a value of any type, including <see cref="RegistryValueType.Other"/> (other apps' data).</summary>
    public void Seed(string key, string? name, RegistryData data) => Create(key)[name ?? string.Empty] = data;

    /// <summary>Seeds an empty key.</summary>
    public void SeedKey(string key) => Create(key);

    public bool DeleteValue(string key, string? name) =>
        _keys.TryGetValue(key, out var values) && values.Remove(name ?? string.Empty);

    public bool KeyExists(string key) => _keys.ContainsKey(key);

    public bool IsKeyEmpty(string key) =>
        _keys.TryGetValue(key, out var values) && values.Count == 0 && !_keys.Keys.Any(k => IsBelow(k, key));

    public bool DeleteKeyTree(string key)
    {
        if (!_keys.ContainsKey(key))
        {
            return false;
        }

        foreach (string k in _keys.Keys.Where(k => k.Equals(key, StringComparison.OrdinalIgnoreCase) || IsBelow(k, key)).ToList())
        {
            _keys.Remove(k);
        }

        return true;
    }

    /// <summary>Every key and value, in order: "key | name | type | text" lines. Equal snapshots mean identical registries.</summary>
    public IReadOnlyList<string> Snapshot() =>
        [.. _keys.SelectMany(k => k.Value.Count == 0
            ? [$"{k.Key}"]
            : k.Value.Select(v => $"{k.Key} | {v.Key} | {v.Value.Type} | {v.Value.Text}"))];

    public IEnumerable<string> Keys => _keys.Keys;

    private SortedDictionary<string, RegistryData> Create(string key)
    {
        // Like CreateSubKey: every parent exists afterwards.
        string[] parts = key.Split('\\');
        for (int i = 1; i <= parts.Length; i++)
        {
            string path = string.Join('\\', parts.Take(i));
            if (!_keys.ContainsKey(path))
            {
                _keys[path] = new SortedDictionary<string, RegistryData>(StringComparer.OrdinalIgnoreCase);
            }
        }

        return _keys[key];
    }

    private static bool IsBelow(string candidate, string key) =>
        candidate.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Counts notifications instead of broadcasting them (no test ever calls SHChangeNotify or WM_SETTINGCHANGE).</summary>
internal sealed class RecordingNotifier : IShellChangeNotifier
{
    public int Associations { get; private set; }

    public int Environment { get; private set; }

    public void AssociationsChanged() => Associations++;

    public void EnvironmentChanged() => Environment++;
}
