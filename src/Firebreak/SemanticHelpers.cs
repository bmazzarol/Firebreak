using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Firebreak;

/// <summary>
/// Semantic model accessors that turn the usual null-forcing failures into
/// located diagnostics instead of generator crashes.
/// </summary>
public static class SemanticHelpers
{
    /// <summary>
    /// The declared symbol of <paramref name="node" />, typed as
    /// <typeparamref name="TSymbol" />.
    /// </summary>
    /// <param name="node">The node to resolve.</param>
    /// <param name="semanticModel">The semantic model to ask.</param>
    /// <param name="cancellationToken">The cancellation token from the driver.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="Descriptors.InternalError" />.
    /// </param>
    /// <typeparam name="TSymbol">The symbol type expected.</typeparam>
    public static Result<TSymbol> GetDeclaredSymbol<TSymbol>(
        SyntaxNode node,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        DiagnosticDescriptor? descriptor = null
    )
        where TSymbol : ISymbol
    {
        var symbol = semanticModel.GetDeclaredSymbol(node, cancellationToken);
        if (symbol is TSymbol typed)
        {
            return typed;
        }

        return GenerationError.At(
            descriptor ?? Descriptors.InternalError,
            "Could not resolve the declared symbol for the target node.",
            node
        );
    }

    /// <summary>
    /// The type of <paramref name="node" />.
    /// </summary>
    /// <param name="node">The node to type.</param>
    /// <param name="semanticModel">The semantic model to ask.</param>
    /// <param name="cancellationToken">The cancellation token from the driver.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="Descriptors.InternalError" />.
    /// </param>
    public static Result<ITypeSymbol> GetTypeInfo(
        SyntaxNode node,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        DiagnosticDescriptor? descriptor = null
    )
    {
        var typeInfo = semanticModel.GetTypeInfo(node, cancellationToken);
        if (typeInfo.Type != null)
        {
            // Result<T>'s implicit conversion does not fire when T is an
            // interface, so this one stays explicit
            return new Ok<ITypeSymbol>(typeInfo.Type);
        }

        return GenerationError.At(
            descriptor ?? Descriptors.InternalError,
            "Could not resolve the type of the target expression.",
            node
        );
    }

    /// <summary>
    /// The compile time constant value of <paramref name="expression" />.
    /// </summary>
    /// <param name="expression">The expression to evaluate.</param>
    /// <param name="semanticModel">The semantic model to ask.</param>
    /// <param name="cancellationToken">The cancellation token from the driver.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="Descriptors.InternalError" />.
    /// </param>
    public static Result<object> GetConstantValue(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        DiagnosticDescriptor? descriptor = null
    )
    {
        var constant = semanticModel.GetConstantValue(expression, cancellationToken);
        if (constant.HasValue)
        {
            return constant.Value!;
        }

        return GenerationError.At(
            descriptor ?? Descriptors.InternalError,
            "Expected a compile time constant value.",
            expression
        );
    }
}
