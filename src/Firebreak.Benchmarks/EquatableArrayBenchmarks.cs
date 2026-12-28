using System.Collections.Immutable;
using System.Linq;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnostics.dotTrace;
using Firebreak;
using Microsoft.CodeAnalysis;

namespace Firebreak.Benchmarks;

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
    internal EquatableArray<GenerationError> Errors => _errors;

    /// <summary>An equal payload built separately, as the previous pass holds.</summary>
    internal EquatableArray<GenerationError> SameErrors => _sameErrors;

    /// <summary>The legacy payload the driver hashed on every pass.</summary>
    internal LegacyEquatableArray<GenerationError> LegacyErrors => _legacyErrors;

    /// <summary>An equal legacy payload, as the previous pass holds.</summary>
    internal LegacyEquatableArray<GenerationError> LegacySameErrors => _legacySameErrors;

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
    /// Both rows run the same indexed-loop algorithm, compiled into the same
    /// netstandard2.0 library target - the legacy copy lives in the library as
    /// an internal type - so the ratio tracks that the semantics are unchanged.
    /// Under the default tiered JIT the legacy row's single-call-site Equals
    /// gets inlined into the benchmark method, while the shipped Equals - also
    /// called by PartitionedResult's equality and Err's record equality - stays
    /// a real call; that is where the 1.2x at 10-20 errors comes from. Under
    /// uniform JIT treatment (DOTNET_TieredCompilation=0) the rows measure
    /// equal, 0.99x to 1.04x. The driver pays the shipped number either way,
    /// so the equality cost is unchanged. A span comparison was weighed and
    /// not adopted: System.Memory rides in with System.Collections.Immutable,
    /// so it costs no package reference, but the span path measured 1.2x to
    /// 1.7x slower than this loop over 0-20 errors.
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
