using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// A pipeline stage that produced a value.
/// </summary>
/// <param name="Value">The value the stage produced.</param>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed record Ok<T>(T Value) : Result<T>
{
    /// <inheritdoc />
    public override bool IsOk => true;

    /// <inheritdoc />
    public override int ErrorCount => 0;

    /// <inheritdoc />
    public override T Unwrap() => Value;

    /// <inheritdoc />
    public override T UnwrapOr(T fallback) => Value;

    /// <inheritdoc />
    public override T UnwrapOrElse(Func<EquatableArray<GenerationError>, T> fallback) => Value;

    /// <inheritdoc />
    public override bool Try(out T value)
    {
        value = Value;
        return true;
    }

    /// <inheritdoc />
    public override Result<T> OrElse(T fallback) => this;

    /// <inheritdoc />
    public override Result<U> Map<U>(Func<T, U> selector, DiagnosticDescriptor? descriptor = null)
    {
        if (selector is null)
        {
            throw new ArgumentNullException(nameof(selector));
        }

        try
        {
            return new Ok<U>(selector(Value));
        }
        catch (LocatedFailureException located)
        {
            return new Err<U>(EquatableArray<GenerationError>.Create(located.Error));
        }
        catch (OperationCanceledException)
        {
            // the compilation stopped, the value is not bad, and reporting a
            // cancelled stage as a generator failure hides the reason it stopped
            throw;
        }
        catch (Exception ex)
        {
            return new Err<U>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.FromException(
                        descriptor ?? FirebreakDescriptors.InternalError,
                        ex,
                        null
                    )
                )
            );
        }
    }

    /// <inheritdoc />
    public override Result<U> FlatMap<U>(
        Func<T, Result<U>> selector,
        DiagnosticDescriptor? descriptor = null
    )
    {
        if (selector is null)
        {
            throw new ArgumentNullException(nameof(selector));
        }

        try
        {
            return selector(Value);
        }
        catch (LocatedFailureException located)
        {
            return new Err<U>(EquatableArray<GenerationError>.Create(located.Error));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new Err<U>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.FromException(
                        descriptor ?? FirebreakDescriptors.InternalError,
                        ex,
                        null
                    )
                )
            );
        }
    }

    /// <inheritdoc />
    public override Result<T> Guard(Func<T, GenerationError?> guard)
    {
        if (guard is null)
        {
            throw new ArgumentNullException(nameof(guard));
        }

        try
        {
            var error = guard(Value);
            return error is null ? this : new Err<T>(EquatableArray<GenerationError>.Create(error));
        }
        catch (LocatedFailureException located)
        {
            return new Err<T>(EquatableArray<GenerationError>.Create(located.Error));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new Err<T>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.FromException(FirebreakDescriptors.InternalError, ex, null)
                )
            );
        }
    }

    /// <inheritdoc />
    public override TResult Match<TResult>(
        Func<T, TResult> onOk,
        Func<EquatableArray<GenerationError>, TResult> onErr
    )
    {
        if (onOk is null)
        {
            throw new ArgumentNullException(nameof(onOk));
        }

        return onOk(Value);
    }

    /// <inheritdoc />
    public override ImmutableArray<Diagnostic> ToDiagnostics() => ImmutableArray<Diagnostic>.Empty;
}
