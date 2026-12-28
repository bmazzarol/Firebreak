using System;
using System.Collections;
using System.Collections.Immutable;

namespace Firebreak;

/// <summary>
/// An <see cref="ImmutableArray{T}" /> that compares by value.
/// </summary>
/// <remarks>
/// <see cref="ImmutableArray{T}" /> uses reference equality, so an error
/// payload built from it is never equal to the payload from the previous
/// compilation pass. Every value that travels through an incremental generator
/// has to be value-equatable for the driver to cache it, which is what this
/// wrapper provides.
/// </remarks>
/// <typeparam name="T">The element type.</typeparam>
public sealed class EquatableArray<T> : IEnumerable<T>, IEquatable<EquatableArray<T>>
{
    private readonly ImmutableArray<T> _items;

    /// <summary>
    /// The hash, computed on first use and kept from then on.
    /// </summary>
    /// <remarks>
    /// The incremental driver hashes the same pipeline value on every
    /// compilation pass, so the hash is worth computing once and caching.
    /// There is no lock: the hash is a pure function of
    /// <see cref="_items" />, which never changes after construction, so a
    /// worst-case double compute produces the same value. <c>int?</c> is a
    /// struct stored as two fields, so on a weakly-ordered memory model a
    /// racing reader could theoretically observe <c>HasValue</c> before the
    /// value and cache 0 permanently; that is academic here, because Roslyn
    /// builds each pipeline's state per compilation and the driver hashes
    /// one instance at a time.
    /// </remarks>
    private int? _cachedHash;

    /// <summary>
    /// Wraps <paramref name="items" />.
    /// </summary>
    /// <param name="items">The items to wrap.</param>
    public EquatableArray(ImmutableArray<T> items)
    {
        _items = items.IsDefault ? ImmutableArray<T>.Empty : items;
    }

    /// <summary>
    /// An empty equatable array.
    /// </summary>
    public static EquatableArray<T> Empty => new EquatableArray<T>(ImmutableArray<T>.Empty);

    /// <summary>
    /// A plain <see cref="ImmutableArray{T}" /> is an
    /// <see cref="EquatableArray{T}" />, so a caller can hand over the array it
    /// already has.
    /// </summary>
    /// <param name="items">The items to wrap.</param>
    public static implicit operator EquatableArray<T>(ImmutableArray<T> items) =>
        new EquatableArray<T>(items);

    /// <summary>
    /// Creates an equatable array from the supplied items.
    /// </summary>
    /// <param name="items">The items to wrap.</param>
    /// <returns>An <see cref="EquatableArray{T}" />.</returns>
    public static EquatableArray<T> Create(params T[] items) =>
        new EquatableArray<T>(items == null ? ImmutableArray<T>.Empty : items.ToImmutableArray());

    /// <summary>
    /// Creates an equatable array from a sequence.
    /// </summary>
    /// <param name="items">The items to wrap.</param>
    /// <returns>An <see cref="EquatableArray{T}" />.</returns>
    public static EquatableArray<T> Create(IEnumerable<T> items) =>
        new EquatableArray<T>(items == null ? ImmutableArray<T>.Empty : items.ToImmutableArray());

    /// <summary>
    /// The number of elements.
    /// </summary>
    public int Count => _items.Length;

    /// <summary>
    /// True when there are no elements.
    /// </summary>
    public bool IsEmpty => _items.Length == 0;

    /// <summary>
    /// The element at <paramref name="index" />.
    /// </summary>
    /// <param name="index">The zero based index.</param>
    public T this[int index] => _items[index];

    /// <summary>
    /// The underlying immutable array.
    /// </summary>
    public ImmutableArray<T> ToImmutableArray() => _items;

    /// <inheritdoc />
    /// <remarks>
    /// A span comparison was weighed and not adopted. A span lives in the
    /// <c>System.Memory</c> package, which netstandard2.0 does not include, but
    /// <c>System.Collections.Immutable</c> - already a dependency here - pulls
    /// <c>System.Memory</c> in transitively, so the comparison would cost no
    /// package reference of its own. Measured over 0-20 errors, the span path
    /// compiled into this library ran 1.2x to 1.7x slower than the indexed
    /// loop, so there is no win to show and the manual loop stays. See
    /// <c>EquatableArrayEqualsBenchmarks</c>.
    /// </remarks>
    public bool Equals(EquatableArray<T> other)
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

    /// <inheritdoc />
    public override bool Equals(object obj) => obj is EquatableArray<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _cachedHash ??= ComputeHash();

    private int ComputeHash()
    {
        var hash = 0;
        foreach (var item in _items)
        {
            hash = hash * 17 + EqualityComparer<T>.Default.GetHashCode(item);
        }

        return hash;
    }

    /// <summary>
    /// Enumerates the wrapped items.
    /// </summary>
    /// <remarks>
    /// The immutable array enumerator is a struct with no per-element bounds
    /// check and no boxing, unlike the hand-rolled indexed iterator loop it
    /// replaces. Enumerating through <see cref="IEnumerable{T}" /> still
    /// boxes it; a caller who controls the loop gets the struct directly.
    /// </remarks>
    public ImmutableArray<T>.Enumerator GetEnumerator() => _items.GetEnumerator();

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_items).GetEnumerator();
}
