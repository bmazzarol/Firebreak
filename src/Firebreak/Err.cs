using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// A pipeline stage that failed, carrying the located diagnostics for the
/// failure.
/// </summary>
/// <remarks>
/// The payload is value-equatable so the incremental driver can compare two
/// identical failures across compilation passes without re-reporting them. A
/// failure that carries no located error is still reported: a stage that failed
/// silently is worse than a stage that says it failed.
/// </remarks>
/// <param name="Errors">The located failures.</param>
/// <typeparam name="T">The value type the stage would have produced.</typeparam>
public sealed record Err<T>(EquatableArray<GenerationError> Errors) : Result<T>
{
    /// <inheritdoc />
    public override bool IsOk => false;

    /// <inheritdoc />
    public override int ErrorCount => Errors.Count;

    /// <inheritdoc />
    public override T Unwrap()
    {
        if (Errors.IsEmpty)
        {
            throw new LocatedFailureException(
                FirebreakDescriptors.InternalError,
                "The stage failed without a located error."
            );
        }

        throw new LocatedFailureException(Errors[0]);
    }

    /// <inheritdoc />
    public override T UnwrapOr(T fallback) => fallback;

    /// <inheritdoc />
    public override T UnwrapOrElse(Func<EquatableArray<GenerationError>, T> fallback) =>
        fallback(Errors);

    /// <inheritdoc />
    public override bool Try(out T value)
    {
        value = default!;
        return false;
    }

    /// <inheritdoc />
    public override Result<T> OrElse(T fallback) => new Ok<T>(fallback);

    /// <inheritdoc />
    /// <remarks>
    /// There is no value to transform, so the selector is never called and the
    /// located failures travel to the next stage untouched.
    /// </remarks>
    public override Result<U> Map<U>(Func<T, U> selector, DiagnosticDescriptor? descriptor = null)
    {
        return new Err<U>(Errors);
    }

    /// <inheritdoc />
    public override Result<U> FlatMap<U>(
        Func<T, Result<U>> selector,
        DiagnosticDescriptor? descriptor = null
    )
    {
        return new Err<U>(Errors);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A guard cannot run against a value that was never produced, so an
    /// existing failure passes through with its diagnostics intact.
    /// </remarks>
    public override Result<T> Guard(Func<T, GenerationError?> guard) => this;

    /// <inheritdoc />
    public override TResult Match<TResult>(
        Func<T, TResult> onOk,
        Func<EquatableArray<GenerationError>, TResult> onErr
    )
    {
        if (onErr is null)
        {
            throw new ArgumentNullException(nameof(onErr));
        }

        return onErr(Errors);
    }

    /// <inheritdoc />
    /// <remarks>
    /// An Err is never silent. A stage that failed without producing a located
    /// error reports the internal error so the compiler still says something.
    /// </remarks>
    public override ImmutableArray<Diagnostic> ToDiagnostics()
    {
        if (Errors.IsEmpty)
        {
            return ImmutableArray.Create(
                GenerationError
                    .Unlocated(
                        FirebreakDescriptors.InternalError,
                        "The stage failed without a located error."
                    )
                    .ToDiagnostic()
            );
        }

        return FirebreakDiagnostics.Distinct(Errors);
    }

    /// <summary>
    /// The first located failure, useful when a stage is known to produce a
    /// single error.
    /// </summary>
    public GenerationError First =>
        Errors.Count > 0
            ? Errors[0]
            : GenerationError.Unlocated(
                FirebreakDescriptors.InternalError,
                "Unknown generator failure."
            );
}
