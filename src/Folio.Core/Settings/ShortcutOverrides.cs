using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Folio.Core.Settings;

/// <summary>
/// One entry of <c>keyboard.shortcuts</c>: a command id and what the user set for it. <see cref="IsText"/> false means the file holds
/// something that is not a string; <see cref="Value"/> is then its JSON text, kept so that writing the setting gives it back.
/// </summary>
public readonly record struct ShortcutOverride(string CommandId, string Value, bool IsText = true);

/// <summary>
/// The user's keyboard shortcuts (<c>keyboard.shortcuts</c>, ADR 0866): only what differs from the defaults, by command id. A value is
/// a gesture (<c>Ctrl+Shift+S</c>) or <see cref="None"/> for a shortcut that was taken away.
/// <para>
/// Core does not know the commands, so it checks nothing but the shape: every entry is kept as the file has it, also for a command
/// this Folio does not know (a newer one may) and for a value that makes no sense. The command registry decides what applies and
/// reports the rest. Immutable, with value equality in any order, like the other settings.
/// </para>
/// </summary>
public sealed class ShortcutOverrides : IReadOnlyList<ShortcutOverride>, IEquatable<ShortcutOverrides>
{
    /// <summary>The value that takes a command's default shortcut away.</summary>
    public const string None = "none";

    private readonly ShortcutOverride[] _items;

    private ShortcutOverrides(ShortcutOverride[] items) => _items = items;

    /// <summary>No overrides: every command has its default.</summary>
    public static ShortcutOverrides Empty { get; } = new([]);

    /// <summary>The overrides in <paramref name="items"/>; of two for one command the later wins.</summary>
    public static ShortcutOverrides From(IEnumerable<ShortcutOverride> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        ShortcutOverrides result = Empty;
        foreach (ShortcutOverride item in items)
        {
            result = result.With(item);
        }

        return result;
    }

    /// <inheritdoc />
    public int Count => _items.Length;

    /// <inheritdoc />
    public ShortcutOverride this[int index] => _items[index];

    /// <summary>The entry of <paramref name="commandId"/>, or null when the command has its default.</summary>
    public ShortcutOverride? Find(string commandId)
    {
        int index = IndexOf(commandId);
        return index < 0 ? null : _items[index];
    }

    /// <summary>The overrides with <paramref name="commandId"/> set to <paramref name="value"/> (a gesture or <see cref="None"/>), in place or at the end.</summary>
    public ShortcutOverrides With(string commandId, string value) => With(new ShortcutOverride(commandId, value));

    /// <summary>The overrides without <paramref name="commandId"/>.</summary>
    public ShortcutOverrides Without(string commandId)
    {
        int index = IndexOf(commandId);
        return index < 0 ? this : Create([.. _items.Where((_, i) => i != index)]);
    }

    /// <inheritdoc />
    public IEnumerator<ShortcutOverride> GetEnumerator() => ((IEnumerable<ShortcutOverride>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    /// <inheritdoc />
    public bool Equals(ShortcutOverrides? other) =>
        other is not null && other._items.Length == _items.Length && _items.All(i => other.Find(i.CommandId) == i);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ShortcutOverrides);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        int hash = _items.Length;
        foreach (ShortcutOverride item in _items)
        {
            hash ^= item.GetHashCode(); // order does not matter
        }

        return hash;
    }

    /// <inheritdoc />
    public override string ToString() => string.Join(", ", _items.Select(i => $"{i.CommandId}: {i.Value}"));

    /// <summary>Reads the setting: any JSON object is accepted, entry by entry.</summary>
    internal static bool TryParse(JsonElement element, out ShortcutOverrides value, out string problem)
    {
        value = Empty;
        if (element.ValueKind != JsonValueKind.Object)
        {
            problem = "expected an object with a shortcut for each command id";
            return false;
        }

        problem = string.Empty;
        value = Create([.. element.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.String
            ? new ShortcutOverride(p.Name, p.Value.GetString()!)
            : new ShortcutOverride(p.Name, p.Value.GetRawText(), IsText: false))]);
        return true;
    }

    /// <summary>The JSON object to write.</summary>
    internal static JsonNode ToJson(ShortcutOverrides value)
    {
        var map = new JsonObject();
        foreach (ShortcutOverride item in value._items)
        {
            map[item.CommandId] = item.IsText ? JsonValue.Create(item.Value) : JsonNode.Parse(item.Value);
        }

        return map;
    }

    private static ShortcutOverrides Create(ShortcutOverride[] items) => items.Length == 0 ? Empty : new ShortcutOverrides(items);

    private ShortcutOverrides With(ShortcutOverride item)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(item.CommandId);
        ArgumentNullException.ThrowIfNull(item.Value);
        int index = IndexOf(item.CommandId);
        if (index < 0)
        {
            return new ShortcutOverrides([.. _items, item]);
        }

        ShortcutOverride[] copy = [.. _items];
        copy[index] = item;
        return new ShortcutOverrides(copy);
    }

    private int IndexOf(string commandId) => Array.FindIndex(_items, i => string.Equals(i.CommandId, commandId, StringComparison.Ordinal));
}
