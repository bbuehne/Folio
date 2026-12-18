using System.Collections;

namespace Folio.Core.Settings;

/// <summary>
/// An immutable list of strings with value equality, the value of a list-of-strings setting (the schema's string-list kind).
/// Value equality matters: the settings records are compared to find which keys changed, and a plain list would compare by reference.
/// Order is kept (it is the order the user wrote). Strings are compared exactly (ordinal); a setting that wants another rule
/// (such as case-insensitive duplicates) applies it before building the list.
/// </summary>
[System.Runtime.CompilerServices.CollectionBuilder(typeof(StringListSetting), nameof(Create))]
public sealed class StringListSetting : IReadOnlyList<string>, IEquatable<StringListSetting>
{
    private readonly string[] _items;

    private StringListSetting(string[] items) => _items = items;

    /// <summary>The empty list.</summary>
    public static StringListSetting Empty { get; } = new([]);

    /// <summary>A list holding a copy of <paramref name="items"/>.</summary>
    public static StringListSetting From(IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        string[] copy = [.. items];
        return copy.Length == 0 ? Empty : new StringListSetting(copy);
    }

    /// <summary>The target of collection expressions: <c>StringListSetting list = ["a", "b"];</c>.</summary>
    public static StringListSetting Create(ReadOnlySpan<string> items) => From(items.ToArray());

    public int Count => _items.Length;

    public string this[int index] => _items[index];

    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    public bool Equals(StringListSetting? other) =>
        other is not null && (ReferenceEquals(this, other) || _items.AsSpan().SequenceEqual(other._items));

    public override bool Equals(object? obj) => Equals(obj as StringListSetting);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (string item in _items)
        {
            hash.Add(item, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => string.Join(", ", _items);
}
