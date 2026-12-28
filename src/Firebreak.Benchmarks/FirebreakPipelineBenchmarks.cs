using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnostics.dotTrace;
using BenchmarkDotNet.Running;
using Firebreak;
using Microsoft.CodeAnalysis;

namespace Firebreak.Benchmarks;

public static class Program
{
    public static void Main(string[] args) =>
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).RunAll(args: args);
}

[DotTraceDiagnoser]
[MemoryDiagnoser]
public class FirebreakPipelineBenchmarks
{
    private static readonly DiagnosticDescriptor Descriptor = new DiagnosticDescriptor(
        "FB9000",
        "Benchmark descriptor",
        "Benchmark failure",
        "Benchmarks",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly Result<string> Success = new Ok<string>("generated source");

    private static readonly Result<string> Failure = new Err<string>(
        EquatableArray<GenerationError>.Create(
            GenerationError.Unlocated(Descriptor, "benchmark failure")
        )
    );

    [Benchmark]
    public Result<string> MapOnOk()
    {
        Result<string> result = Success;

        for (var i = 0; i < 100; i++)
        {
            result = result.Map(value => value + value);
        }

        return result;
    }

    [Benchmark]
    public ImmutableArray<Diagnostic> DiagnosticsFromFailure() => Failure.ToDiagnostics();
}
