using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// The pre-optimization hash, equality and enumeration of
/// <see cref="EquatableArray{T}" />: a hash recomputed on every call, an
/// equality loop that indexes the backing array, and a hand-rolled iterator
/// loop that pays a bounds check per element. Kept as an internal copy so the
/// benchmarks measure old against new compiled into the same target.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
[ExcludeFromCodeCoverage]
internal sealed class LegacyEquatableArray<T> : IEnumerable<T>, IEquatable<LegacyEquatableArray<T>>
{
    private readonly ImmutableArray<T> _items;

    public LegacyEquatableArray(ImmutableArray<T> items) =>
        _items = items.IsDefault ? ImmutableArray<T>.Empty : items;

    public bool Equals(LegacyEquatableArray<T> other)
    {
        if (other is null)
        {
            return false;
        }

        if (_items.Length != other._items.Length)
        {
            return false;
        }

        for (var i = 0; i < _items.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(_items[i], other._items[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object obj) =>
        obj is LegacyEquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 0;
        foreach (var item in _items)
        {
            hash = hash * 17 + EqualityComparer<T>.Default.GetHashCode(item);
        }

        return hash;
    }

    public IEnumerator<T> GetEnumerator()
    {
        for (var index = 0; index < _items.Length; index++)
        {
            yield return _items[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
