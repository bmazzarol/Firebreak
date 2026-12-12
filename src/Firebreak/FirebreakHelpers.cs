using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Firebreak;

/// <summary>
/// Semantic model accessors that turn the usual null-forcing failures into
/// located diagnostics instead of generator crashes.
/// </summary>
public static class FirebreakSemanticHelpers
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
    /// <see cref="FirebreakDescriptors.InternalError" />.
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
            return new Ok<TSymbol>(typed);
        }

        return Fail<TSymbol>(
            descriptor ?? FirebreakDescriptors.InternalError,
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
    /// <see cref="FirebreakDescriptors.InternalError" />.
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
            return new Ok<ITypeSymbol>(typeInfo.Type);
        }

        return Fail<ITypeSymbol>(
            descriptor ?? FirebreakDescriptors.InternalError,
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
    /// <see cref="FirebreakDescriptors.InternalError" />.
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
            return new Ok<object>(constant.Value!);
        }

        return Fail<object>(
            descriptor ?? FirebreakDescriptors.InternalError,
            "Expected a compile time constant value.",
            expression
        );
    }

    private static Result<T> Fail<T>(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode node
    ) =>
        new Err<T>(
            EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, message, node))
        );
}

/// <summary>
/// Attribute reading helpers. These exist because the classic
/// <c>attribute.Arguments.Single()!</c> pattern is the most common source of
/// <c>AD0001</c> in generators.
/// </summary>
public static class FirebreakAttributeHelpers
{
    /// <summary>
    /// The attribute named <paramref name="attributeName" /> on
    /// <paramref name="node" />, qualified or otherwise.
    /// </summary>
    /// <param name="node">The node to search.</param>
    /// <param name="attributeName">The attribute name, without namespace.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    public static Result<AttributeSyntax> TryGetAttribute(
        SyntaxNode node,
        string attributeName,
        DiagnosticDescriptor? descriptor = null
    )
    {
        foreach (var attribute in node.DescendantNodes().OfType<AttributeSyntax>())
        {
            var name = attribute.Name.ToString();
            if (
                string.Equals(name, attributeName, StringComparison.Ordinal)
                || name.EndsWith("." + attributeName, StringComparison.Ordinal)
            )
            {
                return new Ok<AttributeSyntax>(attribute);
            }
        }

        return new Err<AttributeSyntax>(
            EquatableArray<GenerationError>.Create(
                GenerationError.At(
                    descriptor ?? FirebreakDescriptors.InternalError,
                    $"Missing attribute: {attributeName}.",
                    node
                )
            )
        );
    }

    /// <summary>
    /// The argument at <paramref name="index" /> of
    /// <paramref name="attribute" />.
    /// </summary>
    /// <param name="attribute">The attribute to read.</param>
    /// <param name="index">The zero based argument index.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    public static Result<AttributeArgumentSyntax> TryGetArgument(
        AttributeSyntax attribute,
        int index,
        DiagnosticDescriptor? descriptor = null
    )
    {
        var descriptorToUse = descriptor ?? FirebreakDescriptors.InternalError;

        if (attribute.ArgumentList is null)
        {
            return new Err<AttributeArgumentSyntax>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.At(
                        descriptorToUse,
                        "The attribute has no arguments.",
                        attribute
                    )
                )
            );
        }

        var arguments = attribute.ArgumentList.Arguments;
        if (index < 0 || index >= arguments.Count)
        {
            return new Err<AttributeArgumentSyntax>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.At(
                        descriptorToUse,
                        $"Attribute argument {index} is missing.",
                        attribute
                    )
                )
            );
        }

        return new Ok<AttributeArgumentSyntax>(arguments[index]);
    }

    /// <summary>
    /// The string constant at <paramref name="index" /> of
    /// <paramref name="attribute" />.
    /// </summary>
    /// <param name="attribute">The attribute to read.</param>
    /// <param name="index">The zero based argument index.</param>
    /// <param name="semanticModel">The semantic model to ask.</param>
    /// <param name="cancellationToken">The cancellation token from the driver.</param>
    /// <param name="descriptor">
    /// The descriptor to report with. Defaults to
    /// <see cref="FirebreakDescriptors.InternalError" />.
    /// </param>
    public static Result<string> GetConstantStringArgument(
        AttributeSyntax attribute,
        int index,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        DiagnosticDescriptor? descriptor = null
    )
    {
        return FirebreakAttributeHelpers
            .TryGetArgument(attribute, index, descriptor)
            .FlatMap(argument =>
                FirebreakSemanticHelpers
                    .GetConstantValue(
                        argument.Expression,
                        semanticModel,
                        cancellationToken,
                        descriptor
                    )
                    .Map(value => value?.ToString() ?? string.Empty)
            );
    }
}
