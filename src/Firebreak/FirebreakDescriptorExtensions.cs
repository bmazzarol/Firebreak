using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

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

    /// <summary>
    /// A failure located in an additional file, which has no syntax tree to
    /// point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the additional file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailFile(
        this DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span
    ) => GenerationError.AtFile(descriptor, message, path, text, span);

    /// <summary>
    /// A failure located in an additional file, with arguments for the
    /// descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the additional file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailFile(
        this DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span,
        ImmutableArray<string> messageArgs
    ) => GenerationError.AtFile(descriptor, message, path, text, span, messageArgs);
}
