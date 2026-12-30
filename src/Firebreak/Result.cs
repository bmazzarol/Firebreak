using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Firebreak;

/// <summary>
/// The companion for the <see cref="Result{T}" /> family: the single way to
/// build a result, compose results into a pipeline, and turn an escaping
/// exception into a located failure.
/// </summary>
/// <remarks>
/// <see cref="Result{T}" /> is generic, so a factory sitting on it would have to
/// name <c>T</c> at every call site. This companion is not, so
/// <c>Result.Ok(value)</c> infers the type from the value and
/// <c>Result.Err&lt;T&gt;(error)</c> names it only where nothing in the arguments
/// carries it.
/// <para>
/// The two cases are built here as well. <see cref="Firebreak.Ok{T}" /> and
/// <see cref="Firebreak.Err{T}" /> carry no factories of their own, so the
/// wrapping that turns errors into a failure payload lives in one place rather
/// than at every construction site.
/// </para>
/// </remarks>
public static class Result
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
    /// A failed result from an error payload that is already equatable.
    /// </summary>
    /// <param name="errors">The failures to report.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Err<T>(EquatableArray<GenerationError> errors) => new Err<T>(errors);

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
        where TSyntax : class => value is TSyntax narrowed ? Ok(narrowed) : Err<TSyntax>(error);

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

        return errors.Count == 0 ? Ok(values.ToImmutableArray()) : Err<ImmutableArray<T>>(errors);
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
    ) => Err<T>(GenerationError.At(descriptor, message, node));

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
    ) => Err<T>(GenerationError.At(descriptor, message, node, messageArgs));

    /// <summary>
    /// A failure with no syntax node to point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    public static Result<T> Fail<T>(DiagnosticDescriptor descriptor, string message) =>
        Err<T>(GenerationError.Unlocated(descriptor, message));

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
    /// The descriptor used for unexpected exceptions inside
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
            return Ok(action());
        }
        catch (LocatedFailureException located)
        {
            return Err<T>(located.Error);
        }
        catch (OperationCanceledException)
        {
            // a cancelled compilation is not a generator failure, and turning it
            // into one hides the reason the compilation stopped
            throw;
        }
        catch (Exception exception)
        {
            return Err<T>(DecideFailure(onFailure, exception, origin, fallbackDescriptor));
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

        return failures.Count == 0 ? Ok(value) : Err<T>(failures);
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

/// <summary>
/// The value of a single stage in an incremental source generator pipeline:
/// either a success (<see cref="Ok{T}"/>) or a located failure
/// (<see cref="Err{T}"/>).
/// </summary>
/// <remarks>
/// A Roslyn source generator that throws is reported as <c>AD0001</c> and its
/// whole output is dropped for that compilation pass. <see cref="Result{T}"/>
/// keeps failure as data so it can travel through the pipeline, be cached by
/// the incremental driver, and be reported as a located diagnostic against the
/// code that actually caused it.
/// </remarks>
/// <remarks>
/// Build one through <see cref="Result"/>. The conversions below are for the
/// case where the signature already states what <typeparamref name="T" /> is,
/// so a <c>return</c> can hand over the value or the failure directly.
/// </remarks>
/// <typeparam name="T">The value produced by the stage.</typeparam>
public abstract record Result<T>
{
    /// <summary>
    /// Any value is an <see cref="Ok{T}" />.
    /// </summary>
    /// <param name="value">The value to wrap.</param>
    public static implicit operator Result<T>(T value) => new Ok<T>(value);

    /// <summary>
    /// A single <see cref="GenerationError" /> is an <see cref="Err{T}" />.
    /// </summary>
    /// <param name="error">The failure to wrap.</param>
    public static implicit operator Result<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    /// <summary>
    /// A collection of <see cref="GenerationError" /> is an
    /// <see cref="Err{T}" />.
    /// </summary>
    /// <param name="errors">The failures to wrap.</param>
    public static implicit operator Result<T>(EquatableArray<GenerationError> errors) =>
        new Err<T>(errors);

    /// <summary>
    /// True when the stage produced a value.
    /// </summary>
    public abstract bool IsOk { get; }

    /// <summary>
    /// True when the stage failed and carries diagnostics.
    /// </summary>
    public bool IsErr => !IsOk;

    /// <summary>
    /// Applies <paramref name="selector" /> to the value when the stage
    /// succeeded. The selector is never invoked for a failure, and an
    /// exception thrown by the selector is captured as a located error rather
    /// than escaping into the compiler.
    /// </summary>
    /// <param name="selector">The transformation to apply.</param>
    /// <param name="descriptor">
    /// The descriptor used when the selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="U">The value produced by the transformation.</typeparam>
    /// <returns>The transformed result, or the original failure.</returns>
    public abstract Result<U> Map<U>(Func<T, U> selector, DiagnosticDescriptor? descriptor = null);

    /// <summary>
    /// Applies a stage that itself returns a <see cref="Result{T}" />,
    /// flattening the two layers into one. An exception thrown by the selector
    /// is captured as a located error rather than escaping into the compiler.
    /// </summary>
    /// <param name="selector">The next stage in the pipeline.</param>
    /// <param name="descriptor">
    /// The descriptor used when the selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="U">The value produced by the next stage.</typeparam>
    /// <returns>
    /// The failure from either stage, or the value from the second stage.
    /// </returns>
    public abstract Result<U> FlatMap<U>(
        Func<T, Result<U>> selector,
        DiagnosticDescriptor? descriptor = null
    );

    /// <summary>
    /// The LINQ name for <see cref="Map{U}" />: applies
    /// <paramref name="selector" /> to the value when the stage succeeded, and
    /// captures an escaping exception as a located error. Delegates to
    /// <see cref="Map{U}" />, which stays the single implementation.
    /// </summary>
    /// <param name="selector">The transformation to apply.</param>
    /// <param name="descriptor">
    /// The descriptor used when the selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="U">The value produced by the transformation.</typeparam>
    /// <returns>The transformed result, or the original failure.</returns>
    /// <remarks>
    /// The C# query syntax lowers a <c>select</c> clause to <c>Select</c>, so
    /// this alias exists so a whole pipeline can be written declaratively.
    /// </remarks>
    public Result<U> Select<U>(Func<T, U> selector, DiagnosticDescriptor? descriptor = null) =>
        Map(selector, descriptor);

    /// <summary>
    /// The LINQ name for <see cref="FlatMap{U}" />: applies the next stage and
    /// flattens the two layers into one, capturing an escaping selector
    /// exception as a located error. Delegates to <see cref="FlatMap{U}" />,
    /// which stays the single implementation.
    /// </summary>
    /// <param name="selector">The next stage in the pipeline.</param>
    /// <param name="descriptor">
    /// The descriptor used when the selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="U">The value produced by the next stage.</typeparam>
    /// <returns>
    /// The failure from either stage, or the value from the second stage.
    /// </returns>
    /// <remarks>
    /// The C# query syntax lowers each chained <c>from</c> clause to
    /// <c>SelectMany</c>, so this alias exists so a whole pipeline can be
    /// written declaratively.
    /// </remarks>
    public Result<U> SelectMany<U>(
        Func<T, Result<U>> selector,
        DiagnosticDescriptor? descriptor = null
    ) => FlatMap(selector, descriptor);

    /// <summary>
    /// Binds a second stage to the value and combines the two values into the
    /// result of <paramref name="resultSelector" />. The three-argument form
    /// the C# query syntax needs: the compiler fuses the last <c>from</c>
    /// clause with the <c>select</c> clause into one <c>SelectMany</c> call.
    /// </summary>
    /// <param name="collectionSelector">The second stage in the pipeline.</param>
    /// <param name="resultSelector">
    /// Combines the value from this stage with the value from
    /// <paramref name="collectionSelector" />.
    /// </param>
    /// <param name="descriptor">
    /// The descriptor used when either selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="TElement">The value produced by the second stage.</typeparam>
    /// <typeparam name="TResult">The value produced by the combination.</typeparam>
    /// <returns>
    /// The failure from either stage, or the combined value.
    /// </returns>
    public Result<TResult> SelectMany<TElement, TResult>(
        Func<T, Result<TElement>> collectionSelector,
        Func<T, TElement, TResult> resultSelector,
        DiagnosticDescriptor? descriptor = null
    )
    {
        if (collectionSelector is null)
        {
            throw new ArgumentNullException(nameof(collectionSelector));
        }

        if (resultSelector is null)
        {
            throw new ArgumentNullException(nameof(resultSelector));
        }

        return FlatMap(
            value =>
                collectionSelector(value).Map(inner => resultSelector(value, inner), descriptor),
            descriptor
        );
    }

    /// <summary>
    /// Binds a second stage that itself returns a <see cref="Result{T}" /> to
    /// the value, and combines the two values into the result of
    /// <paramref name="resultSelector" />. Flattens both layers, so the query
    /// syntax can chain any number of <c>from</c> clauses.
    /// </summary>
    /// <param name="collectionSelector">The second stage in the pipeline.</param>
    /// <param name="resultSelector">
    /// Combines the value from this stage with the value from
    /// <paramref name="collectionSelector" />.
    /// </param>
    /// <param name="descriptor">
    /// The descriptor used when either selector throws. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    /// <typeparam name="TElement">The value produced by the second stage.</typeparam>
    /// <typeparam name="TResult">The value produced by the combination.</typeparam>
    /// <returns>
    /// The failure from either stage, or the combined value.
    /// </returns>
    public Result<TResult> SelectMany<TElement, TResult>(
        Func<T, Result<TElement>> collectionSelector,
        Func<T, TElement, Result<TResult>> resultSelector,
        DiagnosticDescriptor? descriptor = null
    )
    {
        if (collectionSelector is null)
        {
            throw new ArgumentNullException(nameof(collectionSelector));
        }

        if (resultSelector is null)
        {
            throw new ArgumentNullException(nameof(resultSelector));
        }

        return FlatMap(
            value =>
                collectionSelector(value)
                    .FlatMap(inner => resultSelector(value, inner), descriptor),
            descriptor
        );
    }

    /// <summary>
    /// Runs a validation stage over the value without transforming it. The
    /// guard returns <c>null</c> when the value is acceptable, or the located
    /// failure that makes it unacceptable. A failure that is already in the
    /// pipeline is passed through untouched, so the guard never runs against a
    /// value that does not exist.
    /// </summary>
    /// <param name="guard">The validation to apply to the value.</param>
    /// <remarks>
    /// <see cref="FlatMap{U}" /> replaces the value with whatever the next
    /// stage produces. A guard keeps it, which is what makes it the right shape
    /// for "is this symbol usable" checks that sit between stages.
    /// </remarks>
    /// <returns>
    /// The value unchanged when the guard is happy with it, or the located
    /// failure the guard produced.
    /// </returns>
    public abstract Result<T> Guard(Func<T, GenerationError?> guard);

    /// <summary>
    /// Runs a predicate over the value and fails the stage with
    /// <paramref name="descriptor" /> when the predicate is false.
    /// </summary>
    /// <param name="predicate">The validation to apply to the value.</param>
    /// <param name="descriptor">The descriptor to report a rejected value with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame for the rejected value.</param>
    /// <returns>
    /// The value unchanged when the predicate holds, otherwise a located failure.
    /// </returns>
    public Result<T> Guard(
        Func<T, bool> predicate,
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node = null
    ) => Guard(value => predicate(value) ? null : GenerationError.At(descriptor, message, node));

    /// <summary>
    /// The query syntax name for <see cref="Guard(Func{T, GenerationError?})" />:
    /// the C# compiler lowers each <c>where</c> clause to a <c>Where</c> call, so
    /// this alias exists so a guard can sit inside a query expression. It delegates
    /// to <see cref="Guard(Func{T, GenerationError?})" />, which stays the single
    /// implementation, so every rule above - the value is kept, the failure is the
    /// guard's, and an existing failure passes through untouched - applies to both
    /// names.
    /// </summary>
    /// <param name="guard">
    /// The validation to apply to the value. It returns the located failure that
    /// makes the value unacceptable, or <c>null</c> when the value is acceptable.
    /// </param>
    /// <remarks>
    /// Unlike <c>Where</c> over a sequence, which drops what the predicate
    /// rejects, this keeps the value and turns the rejection into the result's
    /// failure, carrying its descriptor, message and location.
    /// </remarks>
    /// <returns>
    /// The same result when the guard is happy with the value, or the located
    /// failure the guard produced.
    /// </returns>
    public Result<T> Where(Func<T, GenerationError?> guard) => Guard(guard);

    /// <summary>
    /// The located diagnostics carried by this result. Empty for a success.
    /// </summary>
    /// <returns>An immutable array of diagnostics, materialised lazily.</returns>
    public abstract ImmutableArray<Diagnostic> ToDiagnostics();

    /// <summary>
    /// The number of located failures. Zero for a success.
    /// </summary>
    public abstract int ErrorCount { get; }

    /// <summary>
    /// The success value.
    /// </summary>
    /// <exception cref="LocatedFailureException">
    /// Thrown when the result is a failure, carrying the located error.
    /// </exception>
    /// <remarks>
    /// Only use this where a failure should be surfaced loudly - tests and
    /// trusted boundaries. Inside a generator prefer the
    /// <see cref="IsOk" /> and <see cref="Try(out T)" /> checks, or
    /// <c>SourceProductionContext.AddSourceOrReport</c>, so the failure becomes
    /// a diagnostic instead of an <c>AD0001</c>.
    /// </remarks>
    public abstract T Unwrap();

    /// <summary>
    /// The success value, or <paramref name="fallback" /> when the stage failed.
    /// </summary>
    /// <param name="fallback">The value to use for a failure.</param>
    public abstract T UnwrapOr(T fallback);

    /// <summary>
    /// The success value, or a value computed from the located failures.
    /// </summary>
    /// <param name="fallback">Applied to the located failures.</param>
    public abstract T UnwrapOrElse(Func<EquatableArray<GenerationError>, T> fallback);

    /// <summary>
    /// Attempts to read the success value without throwing.
    /// </summary>
    /// <param name="value">The value when the stage succeeded.</param>
    /// <returns>True when the stage succeeded.</returns>
    public abstract bool Try(out T value);

    /// <summary>
    /// Turns a failure into a success, leaving a success untouched.
    /// </summary>
    /// <param name="fallback">The value to use for a failure.</param>
    public abstract Result<T> OrElse(T fallback);
}
