using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Firebreak;

/// <summary>
/// Composition helpers for <see cref="Result{T}" /> values.
/// </summary>
public static class FirebreakPipeline
{
    /// <summary>
    /// A successful result.
    /// </summary>
    /// <param name="value">The value produced by the stage.</param>
    /// <typeparam name="T">The value type.</typeparam>
    public static Result<T> Ok<T>(T value) => new Ok<T>(value);

    /// <summary>
    /// A failed result with a single located error.
    /// </summary>
    /// <param name="error">The failure to report.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Err<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    /// <summary>
    /// A failed result with several located errors.
    /// </summary>
    /// <param name="errors">The failures to report.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Err<T>(IEnumerable<GenerationError> errors) =>
        new Err<T>(EquatableArray<GenerationError>.Create(errors));

    /// <summary>
    /// A failure located at <paramref name="node" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Fail<T>(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode node
    ) =>
        new Err<T>(
            EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, message, node))
        );

    /// <summary>
    /// A failure located at <paramref name="node" /> with message arguments for
    /// the descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Fail<T>(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode node,
        ImmutableArray<string> messageArgs
    ) =>
        new Err<T>(
            EquatableArray<GenerationError>.Create(
                GenerationError.At(descriptor, message, node, messageArgs)
            )
        );

    /// <summary>
    /// A failure with no syntax node to point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Fail<T>(DiagnosticDescriptor descriptor, string message) =>
        new Err<T>(
            EquatableArray<GenerationError>.Create(GenerationError.Unlocated(descriptor, message))
        );

    /// <summary>
    /// Runs <paramref name="action" /> and captures whatever it produces.
    /// </summary>
    /// <remarks>
    /// A <see cref="LocatedFailureException" /> thrown by the action keeps its
    /// own located payload; any other exception is reported against
    /// <paramref name="origin" /> using <paramref name="fallbackDescriptor" />.
    /// </remarks>
    /// <param name="action">The stage to run.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <param name="fallbackDescriptor">
    /// The descriptor used for unexpected exceptions. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="T">The value the stage produces.</typeparam>
    public static Result<T> Capture<T>(
        Func<T> action,
        SyntaxNode? origin = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    )
    {
        return Capture(action, origin, fallbackDescriptor, ImmutableArray<string>.Empty);
    }

    /// <summary>
    /// Runs <paramref name="action" /> and captures whatever it produces, using
    /// <paramref name="fallbackMessageArgs" /> for the fallback descriptor's
    /// message format when the stage throws.
    /// </summary>
    /// <param name="action">The stage to run.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <param name="fallbackDescriptor">
    /// The descriptor used for unexpected exceptions. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <param name="fallbackMessageArgs">
    /// Arguments for the fallback descriptor's message format. The exception
    /// message is always appended as the last argument.
    /// </param>
    /// <typeparam name="T">The value the stage produces.</typeparam>
    public static Result<T> Capture<T>(
        Func<T> action,
        SyntaxNode? origin,
        DiagnosticDescriptor? fallbackDescriptor,
        ImmutableArray<string> fallbackMessageArgs
    )
    {
        try
        {
            return new Ok<T>(action());
        }
        catch (LocatedFailureException located)
        {
            return new Err<T>(EquatableArray<GenerationError>.Create(located.Error));
        }
        catch (Exception ex)
        {
            var args = fallbackMessageArgs.IsDefault
                ? ImmutableArray<string>.Empty
                : fallbackMessageArgs;
            return new Err<T>(
                EquatableArray<GenerationError>.Create(
                    GenerationError
                        .FromException(
                            fallbackDescriptor ?? FirebreakDescriptors.InternalError,
                            ex,
                            origin
                        )
                        .WithMessageArgs(args.Add(ex.Message).ToArray())
                )
            );
        }
    }

    /// <summary>
    /// Splits results into the values that succeeded and the failures that did
    /// not, so one bad input does not discard the good ones.
    /// </summary>
    /// <param name="results">The per-input results, in order.</param>
    /// <typeparam name="T">The value type.</typeparam>
    public static PartitionedResult<T> Partition<T>(IEnumerable<Result<T>> results)
    {
        var values = new List<T>();
        var errors = new List<GenerationError>();

        foreach (var result in results)
        {
            if (result is Ok<T> ok)
            {
                values.Add(ok.Value);
            }
            else if (result is Err<T> error)
            {
                errors.AddRange(error.Errors);
            }
        }

        return new PartitionedResult<T>(
            values.ToImmutableArray(),
            EquatableArray<GenerationError>.Create(errors)
        );
    }

    /// <summary>
    /// Merges many results of the same type. If every result succeeded the
    /// first value wins; otherwise every collected failure is preserved.
    /// </summary>
    /// <param name="results">The results to merge.</param>
    /// <typeparam name="T">The value type.</typeparam>
    public static Result<T> CombineMany<T>(IEnumerable<Result<T>> results)
    {
        Result<T>? firstOk = null;
        var errors = new List<GenerationError>();

        foreach (var result in results)
        {
            if (result is Ok<T> ok)
            {
                firstOk ??= ok;
            }
            else if (result is Err<T> error)
            {
                errors.AddRange(error.Errors);
            }
        }

        if (errors.Count == 0)
        {
            return firstOk
                ?? new Err<T>(
                    EquatableArray<GenerationError>.Create(
                        GenerationError.Unlocated(
                            FirebreakDescriptors.InternalError,
                            "No result was supplied to CombineMany."
                        )
                    )
                );
        }

        return new Err<T>(EquatableArray<GenerationError>.Create(errors));
    }

    /// <summary>
    /// Combines two independent lanes. Both succeed gives the pair; any failure
    /// merges the diagnostics of the failing lanes.
    /// </summary>
    /// <param name="left">The first lane.</param>
    /// <param name="right">The second lane.</param>
    /// <typeparam name="A">The value type of the first lane.</typeparam>
    /// <typeparam name="B">The value type of the second lane.</typeparam>
    public static Result<(A, B)> Zip<A, B>(Result<A> left, Result<B> right)
    {
        if (left is Ok<A> a && right is Ok<B> b)
        {
            return new Ok<(A, B)>((a.Value, b.Value));
        }

        var errors = new List<GenerationError>();
        if (left is Err<A> leftError)
        {
            errors.AddRange(leftError.Errors);
        }

        if (right is Err<B> rightError)
        {
            errors.AddRange(rightError.Errors);
        }

        return new Err<(A, B)>(EquatableArray<GenerationError>.Create(errors));
    }

    /// <summary>
    /// Merges two results of the same type. If either fails, every failure is
    /// kept; if both succeed, the left value wins.
    /// </summary>
    /// <param name="left">The first result.</param>
    /// <param name="right">The second result.</param>
    /// <typeparam name="T">The value type.</typeparam>
    public static Result<T> Combine<T>(Result<T> left, Result<T> right)
    {
        if (left is Ok<T> leftOk && right is Ok<T>)
        {
            return leftOk;
        }

        var errors = new List<GenerationError>();
        if (left is Err<T> leftError)
        {
            errors.AddRange(leftError.Errors);
        }

        if (right is Err<T> rightError)
        {
            errors.AddRange(rightError.Errors);
        }

        return new Err<T>(EquatableArray<GenerationError>.Create(errors));
    }
}
