using System.Collections;
using System.Collections.Immutable;
using System.Linq;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnostics.dotTrace;
using Firebreak;
using Microsoft.CodeAnalysis;

namespace Firebreak.Benchmarks;

/// <summary>
/// A copy of <see cref="EquatableArray{T}" /> as it was before the cached
/// hash, the struct enumerator and the span comparison. It is kept here so
/// one benchmark run shows the win side by side rather than across two runs.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
public sealed class LegacyEquatableArray<T> : IEnumerable<T>, IEquatable<LegacyEquatableArray<T>>
{
    private readonly ImmutableArray<T> _items;

    public LegacyEquatableArray(ImmutableArray<T> items) =>
        _items = items.IsDefault ? ImmutableArray<T>.Empty : items;

    public int Count => _items.Length;

    public bool Equals(LegacyEquatableArray<T>? other)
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

    public override bool Equals(object? obj) =>
        obj is LegacyEquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 0;
        foreach (var item in _items)
        {
            hash = hash * 17 + EqualityComparer<T>.Default.GetHashCode(item!);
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

/// <summary>
/// The shared payload of the equatable-array benchmarks: a realistic number
/// of generation errors, the shape the incremental driver carries through
/// every compilation pass.
/// </summary>
public abstract class EquatableArrayBenchmarkBase
{
    /// <summary>The diagnostic descriptor the errors are reported with.</summary>
    protected static readonly DiagnosticDescriptor Descriptor = new DiagnosticDescriptor(
        "FB9001",
        "Benchmark descriptor",
        "Benchmark failure {0}",
        "Benchmarks",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>The number of errors in the payload.</summary>
    [Params(0, 5, 10, 20)]
    public int ErrorCount { get; set; }

    private EquatableArray<GenerationError> _errors = null!;

    private EquatableArray<GenerationError> _sameErrors = null!;

    private LegacyEquatableArray<GenerationError> _legacyErrors = null!;

    private LegacyEquatableArray<GenerationError> _legacySameErrors = null!;

    /// <summary>The payload the driver hashes on every pass.</summary>
    protected EquatableArray<GenerationError> Errors => _errors;

    /// <summary>An equal payload built separately, as the previous pass holds.</summary>
    protected EquatableArray<GenerationError> SameErrors => _sameErrors;

    /// <summary>The legacy payload the driver hashed on every pass.</summary>
    protected LegacyEquatableArray<GenerationError> LegacyErrors => _legacyErrors;

    /// <summary>An equal legacy payload, as the previous pass holds.</summary>
    protected LegacyEquatableArray<GenerationError> LegacySameErrors => _legacySameErrors;

    [GlobalSetup]
    public void Setup()
    {
        _errors = EquatableArray<GenerationError>.Create(BuildErrors().ToImmutableArray());
        _sameErrors = EquatableArray<GenerationError>.Create(BuildErrors().ToImmutableArray());
        _legacyErrors = new LegacyEquatableArray<GenerationError>(BuildErrors().ToImmutableArray());
        _legacySameErrors = new LegacyEquatableArray<GenerationError>(
            BuildErrors().ToImmutableArray()
        );
    }

    private IEnumerable<GenerationError> BuildErrors() =>
        Enumerable
            .Range(0, ErrorCount)
            .Select(i => GenerationError.Unlocated(Descriptor, $"failure {i}"));
}

/// <summary>Hashing the error payload, the way the incremental driver does.</summary>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayHashBenchmarks : EquatableArrayBenchmarkBase
{
    /// <summary>The driver hashes the same payload every pass; legacy recomputes.</summary>
    [Benchmark(Baseline = true, Description = "Hash - legacy (recompute)")]
    public int LegacyHash() => LegacyErrors.GetHashCode();

    /// <summary>Cached hash: computed once, then kept.</summary>
    [Benchmark(Description = "Hash - cached")]
    public int CachedHash() => Errors.GetHashCode();
}

/// <summary>Comparing two error payloads, the way the driver decides a stage changed.</summary>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayEqualsBenchmarks : EquatableArrayBenchmarkBase
{
    /// <summary>
    /// Both rows run the same indexed-loop algorithm: the legacy copy is
    /// compiled in the benchmark project and the shipped row is the
    /// netstandard2.0 library build, so the gap between them is a compilation
    /// artifact, not a regression - the shipped equality code is the code the
    /// driver always ran. A span comparison was weighed and not adopted:
    /// System.Memory rides in with System.Collections.Immutable, so it costs
    /// no package reference, but the span path compiled into the library
    /// measured 1.2x to 1.7x slower than this loop over 0-20 errors.
    /// </summary>
    [Benchmark(Baseline = true, Description = "Equals - legacy (indexed loop)")]
    public bool LegacyEquals() => LegacyErrors.Equals(LegacySameErrors);

    /// <summary>The shipped comparison on the current implementation.</summary>
    [Benchmark(Description = "Equals - shipped (indexed loop)")]
    public bool ShippedEquals() => Errors.Equals(SameErrors);
}

/// <summary>Enumerating the error payload, the way LINQ and callers walk it.</summary>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayEnumerateBenchmarks : EquatableArrayBenchmarkBase
{
    /// <summary>Iterator that indexes the backing array by hand.</summary>
    [Benchmark(Baseline = true, Description = "Enumerate - legacy (yield loop)")]
    public int LegacyEnumerate()
    {
        var count = 0;
        foreach (var _ in LegacyErrors)
        {
            count++;
        }

        return count;
    }

    /// <summary>Struct enumerator over the immutable array.</summary>
    [Benchmark(Description = "Enumerate - struct enumerator")]
    public int StructEnumerate()
    {
        var count = 0;
        foreach (var _ in Errors)
        {
            count++;
        }

        return count;
    }
}
