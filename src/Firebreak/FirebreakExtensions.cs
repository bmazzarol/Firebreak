using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Firebreak;

/// <summary>
/// Source output helpers for <see cref="SourceProductionContext" />.
/// </summary>
public static class FirebreakSourceOutputExtensions
{
    /// <summary>
    /// Adds the generated source when the stage succeeded, otherwise reports
    /// the located diagnostics.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="hintName">The file name to emit.</param>
    /// <param name="result">The result of the render stage.</param>
    /// <remarks>
    /// This is the boundary where a failure stops being a value and becomes a
    /// compile error at the offending code, which is what keeps a generator
    /// from being reported as <c>AD0001</c>.
    /// <para>
    /// A successful stage that produced no source emits nothing. An empty
    /// generated file is not a useful artifact, and the incremental driver does
    /// not need one.
    /// </para>
    /// </remarks>
    public static void AddSourceOrReport(
        this SourceProductionContext context,
        string hintName,
        Result<string> result
    )
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (!result.IsOk)
        {
            context.ReportDiagnostics(result);
            return;
        }

        var source = result.Unwrap();
        if (string.IsNullOrEmpty(source))
        {
            return;
        }

        context.AddSource(hintName, SourceText.From(source, Encoding.UTF8));
    }

    /// <summary>
    /// Adds the generated source when the stage succeeded, otherwise reports
    /// the located diagnostics.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="hintName">The file name to emit.</param>
    /// <param name="result">The result of the render stage.</param>
    /// <remarks>
    /// A successful stage that produced no text emits nothing, exactly like the
    /// <see cref="string" /> overload. Reporting a success would invent a
    /// diagnostic the author never asked for.
    /// </remarks>
    public static void AddSourceOrReport(
        this SourceProductionContext context,
        string hintName,
        Result<SourceText> result
    )
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (result.IsErr)
        {
            context.ReportDiagnostics(result);
            return;
        }

        var text = result.Unwrap();
        if (text is null || text.Length == 0)
        {
            return;
        }

        context.AddSource(hintName, text);
    }

    /// <summary>
    /// Adds the generated source when the stage succeeded, reporting a
    /// diagnostic instead of crashing when the hint name has already been used.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="hintNames">The names claimed by this generation pass.</param>
    /// <param name="hintName">The file name to emit.</param>
    /// <param name="result">The result of the render stage.</param>
    /// <param name="origin">The code the second file would have come from, so the
    /// diagnostic can point at it.</param>
    /// <remarks>
    /// Roslyn throws on a duplicate hint name, which the compiler reports as
    /// <c>AD0001</c>. Claiming the name first turns that crash into a
    /// <see cref="FirebreakDescriptors.DuplicateHintName" /> diagnostic.
    /// <para>
    /// The registry is scoped to a single source output pass, so create it where
    /// the pass is collected rather than in the generator's constructor. A
    /// registry that outlives the pass would claim the same name in every
    /// incremental run and report a duplicate that never happened.
    /// </para>
    /// </remarks>
    public static void AddSourceOrReport(
        this SourceProductionContext context,
        HintNameRegistry hintNames,
        string hintName,
        Result<string> result,
        SyntaxNode? origin = null
    )
    {
        if (hintNames is null)
        {
            throw new ArgumentNullException(nameof(hintNames));
        }

        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (result.IsErr)
        {
            context.ReportDiagnostics(result);
            return;
        }

        var source = result.Unwrap();
        if (string.IsNullOrEmpty(source))
        {
            return;
        }

        if (!hintNames.TryClaim(hintName))
        {
            context.ReportDiagnostic(
                GenerationError
                    .AtFormat(FirebreakDescriptors.DuplicateHintName, origin, hintName)
                    .ToDiagnostic()
            );
            return;
        }

        context.AddSource(hintName, SourceText.From(source, Encoding.UTF8));
    }

    /// <summary>
    /// Adds the generated source when the stage succeeded, reporting a
    /// diagnostic instead of crashing when the hint name has already been used.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="hintNames">The names claimed by this generation pass.</param>
    /// <param name="hintName">The file name to emit.</param>
    /// <param name="result">The result of the render stage.</param>
    /// <param name="origin">The code the second file would have come from, so the
    /// diagnostic can point at it.</param>
    /// <remarks>
    /// The <see cref="SourceText" /> twin of the text overload, for a generator
    /// that renders into <see cref="SourceText" /> rather than a string.
    /// </remarks>
    public static void AddSourceOrReport(
        this SourceProductionContext context,
        HintNameRegistry hintNames,
        string hintName,
        Result<SourceText> result,
        SyntaxNode? origin = null
    )
    {
        if (hintNames is null)
        {
            throw new ArgumentNullException(nameof(hintNames));
        }

        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (result.IsErr)
        {
            context.ReportDiagnostics(result);
            return;
        }

        var text = result.Unwrap();
        if (text is null || text.Length == 0)
        {
            return;
        }

        if (!hintNames.TryClaim(hintName))
        {
            context.ReportDiagnostic(
                GenerationError
                    .AtFormat(FirebreakDescriptors.DuplicateHintName, origin, hintName)
                    .ToDiagnostic()
            );
            return;
        }

        context.AddSource(hintName, text);
    }

    /// <summary>
    /// Reports every located diagnostic the result carries. Does nothing for a
    /// success.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="result">The result to report.</param>
    /// <typeparam name="T">The value type of the result.</typeparam>
    public static void ReportDiagnostics<T>(this SourceProductionContext context, Result<T> result)
    {
        if (result.IsOk)
        {
            return;
        }

        foreach (var diagnostic in result.ToDiagnostics())
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>
    /// Reports a single located failure, so a call site that has one error in
    /// hand does not have to wrap it in an <see cref="ImmutableArray{T}" />
    /// first.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="error">The failure to report.</param>
    public static void ReportDiagnostics(
        this SourceProductionContext context,
        GenerationError error
    )
    {
        if (error is null)
        {
            throw new ArgumentNullException(nameof(error));
        }

        context.ReportDiagnostic(error.ToDiagnostic());
    }

    /// <summary>
    /// Reports a collection of located failures, which is what a guard or a
    /// partition hands over when there is no value to unwrap.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="errors">The failures to report.</param>
    public static void ReportDiagnostics(
        this SourceProductionContext context,
        IEnumerable<GenerationError> errors
    )
    {
        foreach (var error in errors)
        {
            context.ReportDiagnostic(error.ToDiagnostic());
        }
    }

    /// <summary>
    /// Reports the failures of a partition, leaving the successful values
    /// untouched.
    /// </summary>
    /// <param name="context">The source production context.</param>
    /// <param name="partition">The partition to report.</param>
    /// <typeparam name="T">The value type of the partition.</typeparam>
    public static void ReportDiagnostics<T>(
        this SourceProductionContext context,
        PartitionedResult<T> partition
    )
    {
        foreach (var diagnostic in partition.ToDiagnostics())
        {
            context.ReportDiagnostic(diagnostic);
        }
    }
}

/// <summary>
/// Helpers for the provider half of an incremental generator.
/// </summary>
public static class IncrementalValuesProviderExtensions
{
    /// <summary>
    /// Runs <paramref name="selector" /> over the value of each result, keeping
    /// the failures as they are.
    /// </summary>
    /// <param name="source">The upstream provider of results.</param>
    /// <param name="selector">The transformation to apply to each value.</param>
    /// <param name="descriptor">
    /// The descriptor used when the selector throws.
    /// </param>
    /// <typeparam name="TIn">The value type of the upstream results.</typeparam>
    /// <typeparam name="TOut">The value type of the mapped results.</typeparam>
    /// <returns>A provider of mapped results.</returns>
    public static IncrementalValuesProvider<Result<TOut>> MapResult<TIn, TOut>(
        this IncrementalValuesProvider<Result<TIn>> source,
        Func<TIn, TOut> selector,
        DiagnosticDescriptor? descriptor = null
    )
    {
        return source.Select((result, _) => result.Map(selector, descriptor));
    }

    /// <summary>
    /// Runs a stage that itself returns a <see cref="Result{T}" /> over the
    /// value of each result.
    /// </summary>
    /// <param name="source">The upstream provider of results.</param>
    /// <param name="selector">The next stage in the pipeline.</param>
    /// <typeparam name="TIn">The value type of the upstream results.</typeparam>
    /// <typeparam name="TOut">The value type of the mapped results.</typeparam>
    /// <returns>A provider of mapped results.</returns>
    public static IncrementalValuesProvider<Result<TOut>> FlatMapResult<TIn, TOut>(
        this IncrementalValuesProvider<Result<TIn>> source,
        Func<TIn, Result<TOut>> selector
    )
    {
        return source.Select((result, _) => result.FlatMap(selector));
    }

    /// <summary>
    /// Collects the provider's results into the values that succeeded and the
    /// failures that did not.
    /// </summary>
    /// <param name="source">The provider of results.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>A provider of the partitioned outcome.</returns>
    public static IncrementalValueProvider<PartitionedResult<T>> PartitionResults<T>(
        this IncrementalValuesProvider<Result<T>> source
    )
    {
        return source.Collect().Select((results, _) => FirebreakPipeline.Partition(results));
    }
}

/// <summary>
/// Reporting helpers for diagnostic analyzers.
/// </summary>
public static class FirebreakAnalysisContextExtensions
{
    /// <summary>
    /// Reports every located diagnostic the result carries.
    /// </summary>
    /// <param name="context">The syntax node analysis context.</param>
    /// <param name="result">The result to report.</param>
    /// <typeparam name="T">The value type of the result.</typeparam>
    public static void Report<T>(this SyntaxNodeAnalysisContext context, Result<T> result) =>
        ReportDiagnostics(result, context.ReportDiagnostic);

    /// <summary>
    /// Reports every located diagnostic the result carries.
    /// </summary>
    /// <param name="context">The operation analysis context.</param>
    /// <param name="result">The result to report.</param>
    /// <typeparam name="T">The value type of the result.</typeparam>
    public static void Report<T>(this OperationAnalysisContext context, Result<T> result) =>
        ReportDiagnostics(result, context.ReportDiagnostic);

    /// <summary>
    /// Reports every located diagnostic the result carries.
    /// </summary>
    /// <param name="context">The compilation analysis context.</param>
    /// <param name="result">The result to report.</param>
    /// <typeparam name="T">The value type of the result.</typeparam>
    public static void Report<T>(this CompilationAnalysisContext context, Result<T> result) =>
        ReportDiagnostics(result, context.ReportDiagnostic);

    private static void ReportDiagnostics<T>(Result<T> result, Action<Diagnostic> report)
    {
        if (result.IsOk)
        {
            return;
        }

        foreach (var diagnostic in result.ToDiagnostics())
        {
            report(diagnostic);
        }
    }
}
