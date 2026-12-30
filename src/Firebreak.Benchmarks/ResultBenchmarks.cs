using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnostics.dotTrace;
using Firebreak;
using Microsoft.CodeAnalysis;

namespace Firebreak.Benchmarks;

/// <summary>
/// Chaining <c>Map</c> over a success, which is what a generator pipeline is:
/// resolve, model, render.
/// </summary>
/// <remarks>
/// One hundred stages, each allocating an <c>Ok&lt;T&gt;</c> and a longer
/// string. The number is the cost of the composition rather than of any one
/// stage, because that is what a long pipeline pays per stage.
/// <para>
/// The selector grows the string by one character per stage rather than
/// doubling it. A doubling selector runs out of memory at stage 26, and
/// <c>Map</c> captures the <c>OutOfMemoryException</c> as a located failure, so
/// the remaining 74 stages pass an <c>Err</c> through untouched. That measures
/// the heap, not the pipeline.
/// </para>
/// </remarks>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class ResultMapBenchmarks
{
    private const int StageCount = 100;

    private static readonly Result<string> Success = new Ok<string>("generated source");

    [Benchmark]
    public Result<string> ChainedMap()
    {
        Result<string> result = Success;

        for (var i = 0; i < StageCount; i++)
        {
            result = result.Map(value => value + "!");
        }

        return result;
    }
}

/// <summary>
/// Materialising the diagnostics of a failure, which is what the boundary
/// helpers do when a stage did not succeed.
/// </summary>
[DotTraceDiagnoser]
[MemoryDiagnoser]
public class ResultDiagnosticsBenchmarks
{
    private static readonly DiagnosticDescriptor Descriptor = new DiagnosticDescriptor(
        "FB9000",
        "Benchmark descriptor",
        "Benchmark failure",
        "Benchmarks",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly Result<string> Failure = new Err<string>(
        EquatableArray<GenerationError>.Create(
            GenerationError.Unlocated(Descriptor, "benchmark failure")
        )
    );

    [Benchmark]
    public ImmutableArray<Diagnostic> DiagnosticsFromFailure() => Failure.ToDiagnostics();
}
