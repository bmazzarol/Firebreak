using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// The outcome of splitting a collection of results into the values that
/// succeeded and the failures that did not.
/// </summary>
/// <remarks>
/// This is the shape a generator needs when one bad input should not sink the
/// good ones: the values are still emitted, the failures are still reported.
/// </remarks>
/// <param name="Values">Every value that succeeded, in input order.</param>
/// <param name="Errors">Every located failure, in input order.</param>
/// <typeparam name="T">The value type.</typeparam>
public sealed record PartitionedResult<T>(
    ImmutableArray<T> Values,
    EquatableArray<GenerationError> Errors
)
{
    /// <summary>
    /// True when nothing failed.
    /// </summary>
    public bool HasErrors => Errors.Count > 0;

    /// <summary>
    /// The diagnostics for the failures.
    /// </summary>
    public ImmutableArray<Diagnostic> ToDiagnostics()
    {
        var diagnostics = new Diagnostic[Errors.Count];
        var index = 0;
        foreach (var error in Errors)
        {
            diagnostics[index++] = error.ToDiagnostic();
        }

        return diagnostics.ToImmutableArray();
    }

    /// <summary>
    /// Value equality, so the partition can be cached by the incremental driver.
    /// </summary>
    /// <param name="other">The partition to compare with.</param>
    public bool Equals(PartitionedResult<T> other)
    {
        if (other is null)
        {
            return false;
        }

        if (Values.Length != other.Values.Length)
        {
            return false;
        }

        for (var i = 0; i < Values.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(Values[i], other.Values[i]))
            {
                return false;
            }
        }

        return Errors.Equals(other.Errors);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = Errors.GetHashCode();
        foreach (var value in Values)
        {
            hash = hash * 17 + EqualityComparer<T>.Default.GetHashCode(value);
        }

        return hash;
    }
}
