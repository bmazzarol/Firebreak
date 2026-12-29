using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Firebreak;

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
/// <typeparam name="T">The value produced by the stage.</typeparam>
public abstract record Result<T>
{
    /// <summary>
    /// A successful result carrying <paramref name="value" />.
    /// </summary>
    /// <param name="value">The value produced by the stage.</param>
    /// <returns>An <see cref="Ok{T}" /> result.</returns>
    public static Result<T> Ok(T value) => new Ok<T>(value);

    /// <summary>
    /// A failed result carrying a single located error.
    /// </summary>
    /// <param name="error">The failure to report.</param>
    /// <returns>An <see cref="Err{T}" /> result.</returns>
    public static Result<T> Err(GenerationError error) => ErrFactory.Create<T>(error);

    /// <summary>
    /// A failed result carrying several located errors.
    /// </summary>
    /// <param name="errors">The failures to report.</param>
    /// <returns>An <see cref="Err{T}" /> result.</returns>
    public static Result<T> Err(EquatableArray<GenerationError> errors) =>
        ErrFactory.Create<T>(errors);

    /// <summary>
    /// Any value is an <see cref="Ok{T}" />.
    /// </summary>
    /// <param name="value">The value to wrap.</param>
    public static implicit operator Result<T>(T value) => new Ok<T>(value);

    /// <summary>
    /// A single <see cref="GenerationError" /> is an <see cref="Err{T}" />.
    /// </summary>
    /// <param name="error">The failure to wrap.</param>
    public static implicit operator Result<T>(GenerationError error) => ErrFactory.Create<T>(error);

    /// <summary>
    /// A collection of <see cref="GenerationError" /> is an
    /// <see cref="Err{T}" />.
    /// </summary>
    /// <param name="errors">The failures to wrap.</param>
    public static implicit operator Result<T>(EquatableArray<GenerationError> errors) =>
        ErrFactory.Create<T>(errors);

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
