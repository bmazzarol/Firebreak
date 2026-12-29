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
    public static Result<T> Err<T>(GenerationError error) => ErrFactory.Create<T>(error);

    /// <summary>
    /// A failed result with several located errors.
    /// </summary>
    /// <param name="errors">The failures to report.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Err<T>(IEnumerable<GenerationError> errors) =>
        ErrFactory.Create<T>(errors);

    /// <summary>
    /// A result from a value that may not exist: the value when it is present,
    /// the failure when it is null. Roslyn hands generators symbols, nodes and
    /// parsed types that may be null, and this is the shape that check takes
    /// over and over - the <c>ok_or</c> of the Result world. A reference type
    /// fails on null, a nullable value type fails without a value, and a plain
    /// value type always succeeds.
    /// </summary>
    /// <param name="value">The value the stage produced, or null.</param>
    /// <param name="error">The failure to report when the value is null.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    /// <returns>Ok with the value, or Err with the failure.</returns>
    public static Result<T> From<T>(T? value, GenerationError error) =>
        value is null ? Err<T>(error) : Ok(value);

    /// <summary>
    /// A result from a value that may not be the type the stage needs: the
    /// narrowed value when it is of the type, the failure when it is not. A
    /// generator is handed <see cref="SyntaxNode" />s and <see cref="ISymbol" />s
    /// and asked to narrow them; this is the narrowing as a value, so a stage
    /// that cannot narrow reports instead of casting blind.
    /// </summary>
    /// <param name="value">The value to narrow.</param>
    /// <param name="error">The failure to report when the value is not of the type.</param>
    /// <typeparam name="TSyntax">The type the stage needs.</typeparam>
    /// <returns>Ok with the narrowed value, or Err with the failure.</returns>
    public static Result<TSyntax> Cast<TSyntax>(object? value, GenerationError error)
        where TSyntax : class
        => value is TSyntax narrowed ? Ok(narrowed) : Err<TSyntax>(error);

    /// <summary>
    /// A result from a sequence of results: Ok with every value when every stage
    /// succeeded, Err with every failure when any did not. Where
    /// <see cref="Partition{T}(IEnumerable{Result{T}})" /> keeps the values and
    /// the failures together, <c>Collect</c> keeps the values only when there are
    /// no failures - the shape a fold over per-item results takes when partial
    /// work is not worth keeping.
    /// </summary>
    /// <param name="results">The results to fold.</param>
    /// <typeparam name="T">The value type of the stages.</typeparam>
    /// <returns>Ok with every value, or Err with every failure.</returns>
    public static Result<ImmutableArray<T>> Collect<T>(IEnumerable<Result<T>> results)
    {
        if (results is null)
        {
            throw new ArgumentNullException(nameof(results));
        }

        var values = new List<T>();
        var errors = new List<GenerationError>();

        foreach (var result in results)
        {
            if (result is Ok<T> ok)
            {
                values.Add(ok.Value);
            }
            else if (result is Err<T> err)
            {
                errors.AddRange(err.Errors);
            }
        }

        return errors.Count == 0
            ? Ok(values.ToImmutableArray())
            : Err<ImmutableArray<T>>(errors);
    }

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
    ) => ErrFactory.Create<T>(GenerationError.At(descriptor, message, node));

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
    ) => ErrFactory.Create<T>(GenerationError.At(descriptor, message, node, messageArgs));

    /// <summary>
    /// A failure with no syntax node to point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Fail<T>(DiagnosticDescriptor descriptor, string message) =>
        ErrFactory.Create<T>(GenerationError.Unlocated(descriptor, message));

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
    /// Runs <paramref name="action" /> and captures whatever it produces, using
    /// a single <paramref name="fallbackMessage" /> argument for the fallback
    /// descriptor's message format when the stage throws.
    /// </summary>
    /// <remarks>
    /// This is the convenience shape of the
    /// <see cref="ImmutableArray{T}" /> overload for the one-argument case:
    /// the caller hands over the argument itself instead of wrapping it with
    /// <c>ImmutableArray.Create</c>. Pass <c>null</c> when there
    /// is nothing to add, which reports the fallback exactly as the three
    /// argument overload does. The exception message is still appended as the
    /// last argument.
    /// </remarks>
    /// <param name="action">The stage to run.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <param name="fallbackDescriptor">
    /// The descriptor used for unexpected exceptions. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <param name="fallbackMessage">
    /// The single argument for the fallback descriptor's message format, or
    /// <c>null</c> when there is nothing to add.
    /// </param>
    /// <typeparam name="T">The value the stage produces.</typeparam>
    public static Result<T> Capture<T>(
        Func<T> action,
        SyntaxNode? origin,
        DiagnosticDescriptor? fallbackDescriptor,
        string? fallbackMessage
    ) =>
        Capture(
            action,
            origin,
            fallbackDescriptor,
            fallbackMessage is null
                ? ImmutableArray<string>.Empty
                : ImmutableArray.Create(fallbackMessage)
        );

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

        return CaptureStage(action, onFailure, origin, fallbackDescriptor);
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
            exception =>
                exception is not TException expected
                    ? InternalFailure(exception, origin, fallbackDescriptor)
                    : onFailure(expected),
            origin,
            fallbackDescriptor
        );
    }

    private static Result<T> CaptureStage<T>(
        Func<T> action,
        Func<Exception, GenerationError> onFailure,
        SyntaxNode? origin,
        DiagnosticDescriptor? fallbackDescriptor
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
        catch (Exception exception)
        {
            return FailWith<T>(DecideFailure(onFailure, exception, origin, fallbackDescriptor));
        }
    }

    // The handler is the part that can go wrong: it may throw, or return nothing,
    // and either still has to become a diagnostic. Letting it escape lands the
    // generator on AD0001 with no location the author can act on.
    private static GenerationError DecideFailure(
        Func<Exception, GenerationError> onFailure,
        Exception exception,
        SyntaxNode? origin,
        DiagnosticDescriptor? fallbackDescriptor
    )
    {
        try
        {
            return onFailure(exception) ?? InternalFailure(exception, origin, fallbackDescriptor);
        }
        catch (Exception handler)
        {
            return InternalFailure(handler, origin, fallbackDescriptor);
        }
    }

    private static Result<T> FailWith<T>(GenerationError error) => ErrFactory.Create<T>(error);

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

        return failures.Count == 0 ? new Ok<T>(value) : ErrFactory.Create<T>(failures);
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
}
