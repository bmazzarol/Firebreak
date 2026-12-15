using System;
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
        // a caller that passes no arguments gets an empty array rather than the
        // default ImmutableArray, whose backing array is null and blows up on Add
        var messageArgs = fallbackMessageArgs.IsDefault
            ? ImmutableArray<string>.Empty
            : fallbackMessageArgs;

        return Capture(
            action,
            ex =>
                GenerationError
                    .FromException(
                        fallbackDescriptor ?? FirebreakDescriptors.InternalError,
                        ex,
                        origin
                    )
                    .WithMessageArgs(messageArgs.Add(ex.Message).ToArray()),
            origin
        );
    }

    /// <summary>
    /// Runs <paramref name="action" /> and turns any exception it throws into a
    /// failure decided by <paramref name="onFailure" />.
    /// </summary>
    /// <remarks>
    /// This is the overload to reach for when the exception carries information
    /// the descriptor needs - a token position, a file, a value - because it
    /// avoids throwing a <see cref="LocatedFailureException" /> from inside a
    /// <see cref="Capture{T}(Func{T}, SyntaxNode, DiagnosticDescriptor, ImmutableArray{string})" />.
    /// </remarks>
    /// <param name="action">The stage to run.</param>
    /// <param name="onFailure">Builds the located failure from the exception.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <param name="fallbackDescriptor">
    /// The descriptor used for an unexpected exception inside
    /// <paramref name="onFailure" /> itself.
    /// </param>
    /// <typeparam name="T">The value the stage produces.</typeparam>
    /// <remarks>
    /// The handler comes second, in the same position as the typed capture that
    /// takes a handler. A handler and a descriptor in the same slot would make a
    /// call like <c>Capture(stage, node, null)</c> ambiguous, and a null handler
    /// is a mistake worth catching at the call rather than at the exception.
    /// </remarks>
    public static Result<T> Capture<T>(
        Func<T> action,
        Func<Exception, GenerationError> onFailure,
        SyntaxNode? origin = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    )
    {
        if (onFailure is null)
        {
            throw new ArgumentNullException(nameof(onFailure));
        }

        return CaptureStage(
            action,
            ex =>
            {
                try
                {
                    return onFailure(ex) ?? InternalFailure(ex, origin, fallbackDescriptor);
                }
                catch (Exception handler)
                {
                    // the handler blew up while building the diagnostic; the
                    // stage still has to report something
                    return InternalFailure(handler, origin, fallbackDescriptor);
                }
            }
        );
    }

    /// <summary>
    /// Runs <paramref name="action" />, handling <paramref name="onFailure" />
    /// for <typeparamref name="TException" /> and falling back to
    /// <paramref name="fallbackDescriptor" /> for anything else.
    /// </summary>
    /// <param name="action">The stage to run.</param>
    /// <param name="onFailure">Builds the located failure from the expected exception.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <param name="fallbackDescriptor">
    /// The descriptor used for exceptions that are not
    /// <typeparamref name="TException" />.
    /// </param>
    /// <typeparam name="T">The value the stage produces.</typeparam>
    /// <typeparam name="TException">The exception the stage expects to handle.</typeparam>
    public static Result<T> Capture<T, TException>(
        Func<T> action,
        Func<TException, GenerationError> onFailure,
        SyntaxNode? origin = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    )
        where TException : Exception
    {
        if (onFailure is null)
        {
            throw new ArgumentNullException(nameof(onFailure));
        }

        return CaptureStage(
            action,
            ex =>
            {
                if (ex is not TException expected)
                {
                    return InternalFailure(ex, origin, fallbackDescriptor);
                }

                // an exception from the handler is still a stage failure.
                // letting it escape would land the generator on AD0001 with
                // no location the author can act on
                try
                {
                    return onFailure(expected) ?? InternalFailure(ex, origin, fallbackDescriptor);
                }
                catch (Exception handler)
                {
                    return InternalFailure(handler, origin, fallbackDescriptor);
                }
            }
        );
    }

    private static Result<T> CaptureStage<T>(
        Func<T> action,
        Func<Exception, GenerationError> onFailure
    )
    {
        try
        {
            return new Ok<T>(action());
        }
        catch (LocatedFailureException located)
        {
            return FailWith<T>(located.Error);
        }
        catch (OperationCanceledException)
        {
            // a cancelled compilation is not a generator failure, and turning it
            // into one hides the reason the compilation stopped
            throw;
        }
        catch (Exception ex)
        {
            try
            {
                return FailWith<T>(onFailure(ex) ?? InternalFailure(ex, null, null));
            }
            catch (Exception handler)
            {
                // the handler blew up while building the diagnostic, so the
                // stage reports the handler failure instead of crashing the driver
                return FailWith<T>(InternalFailure(handler, null, null));
            }
        }
    }

    private static Result<T> FailWith<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    private static GenerationError InternalFailure(
        Exception exception,
        SyntaxNode? origin,
        DiagnosticDescriptor? descriptor
    ) =>
        GenerationError.FromException(
            descriptor ?? FirebreakDescriptors.InternalError,
            exception,
            origin
        );

    /// <summary>
    /// Runs every guard against the value and collects every failure they
    /// report.
    /// </summary>
    /// <remarks>
    /// A guard asks one question, so it stops at the first problem. Validation is
    /// usually several independent questions, and reporting only the first one
    /// hides the rest of the work the author has to do.
    /// </remarks>
    /// <param name="value">The value to validate.</param>
    /// <param name="guards">The questions to ask. Each returns a failure, or
    /// null when the value is fine.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>Ok when every guard passed, Err with every failure collected.</returns>
    public static Result<T> Validate<T>(T value, params Func<T, GenerationError?>[] guards)
    {
        if (guards is null)
        {
            throw new ArgumentNullException(nameof(guards));
        }

        var failures = new List<GenerationError>();

        foreach (var guard in guards)
        {
            if (guard is null)
            {
                throw new ArgumentNullException(nameof(guards));
            }

            try
            {
                var error = guard(value);
                if (error is not null)
                {
                    failures.Add(error);
                }
            }
            catch (LocatedFailureException located)
            {
                failures.Add(located.Error);
            }
            catch (OperationCanceledException)
            {
                // a cancelled compilation is not a guard failure; reporting it as
                // one makes it look like the value was bad
                throw;
            }
            catch (Exception ex)
            {
                failures.Add(
                    GenerationError.FromException(FirebreakDescriptors.InternalError, ex, null)
                );
            }
        }

        return failures.Count == 0
            ? new Ok<T>(value)
            : new Err<T>(EquatableArray<GenerationError>.Create(failures));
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
