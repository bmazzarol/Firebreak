using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Firebreak;

/// <summary>
/// Failure constructors that hang off the descriptor a generator already has.
/// </summary>
/// <remarks>
/// A <see cref="GenerationError" /> converts to <see cref="Result{T}" />
/// implicitly, so a stage can return a failure without naming the type it would
/// have produced.
/// </remarks>
public static class FirebreakDescriptorExtensions
{
    /// <summary>
    /// A failure described by this descriptor, located at
    /// <paramref name="node" /> when one is given.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame, if any.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError Fail(
        this DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node = null
    ) => GenerationError.At(descriptor, message, node);

    /// <summary>
    /// A failure described by this descriptor, with arguments for the
    /// descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame, if any.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError Fail(
        this DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node,
        ImmutableArray<string> messageArgs
    ) => GenerationError.At(descriptor, message, node, messageArgs);
}
