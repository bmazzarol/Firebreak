using System.Collections.Generic;

namespace Firebreak;

/// <summary>
/// The single construction site for <see cref="Err{T}" /> values.
/// </summary>
/// <remarks>
/// Every helper that builds a failure - the <see cref="Result{T}" /> factories,
/// the implicit conversions, the <see cref="FirebreakPipeline" /> helpers -
/// routes through here, so the empty and default handling of the error payload
/// lives in one place instead of being repeated at every call site.
/// </remarks>
internal static class ErrFactory
{
    /// <summary>
    /// Builds a failure carrying a single located error.
    /// </summary>
    /// <param name="error">The failure to carry.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    /// <returns>An <see cref="Err{T}" /> with the error.</returns>
    internal static Err<T> Create<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    /// <summary>
    /// Builds a failure carrying several located errors.
    /// </summary>
    /// <param name="errors">The failures to carry.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    /// <returns>An <see cref="Err{T}" /> with every error.</returns>
    internal static Err<T> Create<T>(IEnumerable<GenerationError> errors) =>
        new Err<T>(EquatableArray<GenerationError>.Create(errors));

    /// <summary>
    /// Builds a failure from an error payload that is already equatable.
    /// </summary>
    /// <param name="errors">The failures to carry.</param>
    /// <typeparam name="T">The value type the stage would have produced.</typeparam>
    /// <returns>An <see cref="Err{T}" /> wrapping the payload.</returns>
    internal static Err<T> Create<T>(EquatableArray<GenerationError> errors) => new Err<T>(errors);
}
