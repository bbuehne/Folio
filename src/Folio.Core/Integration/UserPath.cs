using Folio.Core.Paths;

namespace Folio.Core.Integration;

/// <summary>What a change to the user's PATH did.</summary>
public enum UserPathChange
{
    /// <summary>The entry was appended (or the value created).</summary>
    Added,

    /// <summary>The entry was already there; nothing was written.</summary>
    AlreadyPresent,

    /// <summary>Every copy of the entry was removed.</summary>
    Removed,

    /// <summary>The entry was not there; nothing was written.</summary>
    NotPresent,

    /// <summary>The value has a type other than REG_SZ or REG_EXPAND_SZ; Folio left it alone.</summary>
    UnsupportedValueType,
}

/// <summary>
/// Editing a semicolon-separated PATH list (ADR 0722) without disturbing anything else in it: other entries keep their
/// order, spelling, quotes, environment references and even empty segments byte for byte. Entries are compared
/// case-insensitively, ignoring surrounding quotes and one trailing backslash; environment references are never expanded.
/// </summary>
public static class PathList
{
    /// <summary>True when <paramref name="list"/> holds <paramref name="entry"/>.</summary>
    public static bool Contains(string? list, string entry)
    {
        ArgumentException.ThrowIfNullOrEmpty(entry);
        return !string.IsNullOrEmpty(list) && Segments(list).Any(segment => Same(segment, entry));
    }

    /// <summary>
    /// <paramref name="list"/> with <paramref name="entry"/> appended, or unchanged when it is already there. An entry that
    /// contains a semicolon is written in quotes (the PATH convention).
    /// </summary>
    public static string Add(string? list, string entry)
    {
        ArgumentException.ThrowIfNullOrEmpty(entry);
        if (Contains(list, entry))
        {
            return list!;
        }

        string written = entry.Contains(';', StringComparison.Ordinal) ? "\"" + entry + "\"" : entry;
        if (string.IsNullOrEmpty(list))
        {
            return written;
        }

        // A list that ends with ';' keeps ending with one, so Remove gives back exactly the list Add started from.
        return list.EndsWith(';') ? list + written + ";" : list + ";" + written;
    }

    /// <summary><paramref name="list"/> without any copy of <paramref name="entry"/>; every other segment is kept as it was.</summary>
    public static string Remove(string list, string entry)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentException.ThrowIfNullOrEmpty(entry);
        if (!Contains(list, entry))
        {
            return list;
        }

        // Segments split only at separators, so joining the kept ones with ';' gives them back exactly as they were.
        return string.Join(';', Segments(list).Where(segment => !Same(segment, entry)));
    }

    /// <summary>The raw segments of a PATH list: split at semicolons outside double quotes (Windows' rule), nothing trimmed.</summary>
    public static IReadOnlyList<string> Segments(string list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var segments = new List<string>();
        int start = 0;
        bool quoted = false;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] == '"')
            {
                quoted = !quoted;
            }
            else if (list[i] == ';' && !quoted)
            {
                segments.Add(list[start..i]);
                start = i + 1;
            }
        }

        segments.Add(list[start..]);
        return segments;
    }

    private static bool Same(string segment, string entry) =>
        string.Equals(Normalize(segment), Normalize(entry), PathIdentity.Comparison);

    private static string Normalize(string value)
    {
        string v = value.Trim();
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
        {
            v = v[1..^1];
        }

        return v.Length > 3 && v.EndsWith('\\') ? v[..^1] : v;
    }
}

/// <summary>
/// The user's PATH: <c>HKCU\Environment</c>, value <c>Path</c> (relative to the <see cref="IRegistryAccess"/> root;
/// ADR 0722). The value keeps its type (REG_EXPAND_SZ or REG_SZ); a missing value is created as REG_EXPAND_SZ, like
/// Windows does. A value of any other type is never rewritten.
/// </summary>
public static class UserPath
{
    public const string EnvironmentKey = "Environment";
    public const string ValueName = "Path";

    /// <summary>True when the user's PATH (REG_SZ or REG_EXPAND_SZ) holds <paramref name="entry"/>. Reads only.</summary>
    public static bool Contains(IRegistryAccess registry, string entry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return registry.GetValue(EnvironmentKey, ValueName) is { Type: RegistryValueType.String or RegistryValueType.ExpandString } current
            && PathList.Contains(current.Text, entry);
    }

    /// <summary>Appends <paramref name="entry"/> unless it is already there.</summary>
    public static UserPathChange Add(IRegistryAccess registry, string entry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        RegistryData? current = registry.GetValue(EnvironmentKey, ValueName);
        if (current is { Type: not (RegistryValueType.String or RegistryValueType.ExpandString) })
        {
            return UserPathChange.UnsupportedValueType;
        }

        string text = current?.Text ?? string.Empty;
        if (PathList.Contains(text, entry))
        {
            return UserPathChange.AlreadyPresent;
        }

        RegistryValueType type = current?.Type ?? RegistryValueType.ExpandString;
        registry.SetValue(EnvironmentKey, ValueName, new RegistryData(type, PathList.Add(text, entry)));
        return UserPathChange.Added;
    }

    /// <summary>
    /// Removes every copy of <paramref name="entry"/> and nothing else. When that leaves the value empty (Folio created it,
    /// or it held only Folio's entry) the value is deleted.
    /// </summary>
    public static UserPathChange Remove(IRegistryAccess registry, string entry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        RegistryData? current = registry.GetValue(EnvironmentKey, ValueName);
        if (current is null)
        {
            return UserPathChange.NotPresent;
        }

        if (current.Value.Type is not (RegistryValueType.String or RegistryValueType.ExpandString))
        {
            return UserPathChange.UnsupportedValueType;
        }

        if (!PathList.Contains(current.Value.Text, entry))
        {
            return UserPathChange.NotPresent;
        }

        string remaining = PathList.Remove(current.Value.Text, entry);
        if (remaining.Length == 0)
        {
            registry.DeleteValue(EnvironmentKey, ValueName);
        }
        else
        {
            registry.SetValue(EnvironmentKey, ValueName, current.Value with { Text = remaining });
        }

        return UserPathChange.Removed;
    }
}
