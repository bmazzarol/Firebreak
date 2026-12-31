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

    /// <summary>The payload the driver hashes on every pass.</summary>
    internal EquatableArray<GenerationError> Errors => _errors;

    /// <summary>An equal payload built separately, as the previous pass holds.</summary>
    internal EquatableArray<GenerationError> SameErrors => _sameErrors;

    [GlobalSetup]
    public void Setup()
    {
        _errors = EquatableArray<GenerationError>.Create(BuildErrors().ToImmutableArray());
        _sameErrors = EquatableArray<GenerationError>.Create(BuildErrors().ToImmutableArray());
    }

    private IEnumerable<GenerationError> BuildErrors() =>
        Enumerable
            .Range(0, ErrorCount)
            .Select(i => GenerationError.Unlocated(Descriptor, $"failure {i}"));
}

/// <summary>Hashing the error payload, the way the incremental driver does.</summary>
/// <remarks>
/// The hash is cached on first use, so this measures the warm path - the one
/// the driver takes on every compilation pass after the first. The remarks on
/// <c>EquatableArray{T}.GetHashCode</c> carry the reasoning, including why
/// there is no lock.
/// </remarks>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayHashBenchmarks : EquatableArrayBenchmarkBase
{
    [Benchmark]
    public int Hash() => Errors.GetHashCode();
}

/// <summary>Comparing two error payloads, the way the driver decides a stage changed.</summary>
/// <remarks>
/// A caveat on reading any Firebreak number. Under the default tiered JIT, an
/// <c>Equals</c> whose only call site is the benchmark method is inlined into
/// it, while the same method reached from <c>PartitionedResult{T}</c> equality
/// and the <c>Err{T}</c> record equality stays a real call. A benchmark that
/// isolates one call site therefore reads faster than the driver sees it.
/// Measured against the pre-optimisation copy of this type - the same indexed
/// loop, compiled into the same netstandard2.0 target - the two rows sat 1.2x
/// apart at 10-20 errors under tiered compilation, and within 0.99x to 1.04x
/// under <c>DOTNET_TieredCompilation=0</c>. The driver pays the real-call
/// number either way, which is why the comparison was dropped rather than
/// kept as a baseline.
/// </remarks>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayEqualsBenchmarks : EquatableArrayBenchmarkBase
{
    [Benchmark]
    public bool Equals() => Errors.Equals(SameErrors);
}

/// <summary>Enumerating the error payload, the way LINQ and callers walk it.</summary>
/// <remarks>
/// <c>EquatableArray{T}.GetEnumerator</c> returns the immutable array's struct
/// enumerator, so this counts without the per-element bounds check and the
/// iterator allocation a hand-rolled <c>yield</c> loop pays. The remarks on
/// that method carry the full reasoning.
/// </remarks>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class EquatableArrayEnumerateBenchmarks : EquatableArrayBenchmarkBase
{
    [Benchmark]
    public int Enumerate()
    {
        var count = 0;
        foreach (var _ in Errors)
        {
            count++;
        }

        return count;
    }
}
